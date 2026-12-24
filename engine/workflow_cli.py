"""地理自动化工作流引擎 CLI 统一入口（workflow_cli.py）。

【所属模块与职责】Python 端唯一命令行调度入口（同时用于源码运行与 PyInstaller 打包为
  engine_bin\\geo_workflow_engine.exe），统一管理 PROJ/GDAL/证书运行环境、子命令分发、
  运行目录互斥锁、敏感参数脱敏以及 stdout JSON 指针输出。
【上游谁调用本文件】由 C# 端 Workflow\\PythonWorkflowRunner.cs 通过子进程调用
  （支持 check-env / validate-grid / run / ahp / china-cache 五个子命令），也可由终端直接调用自检。
【本文件向下调用谁】
  - rs-preprocess      -> geo_workflow.rs_preprocess.run()（内部按需调 gee_export.py）
  - terrain-reclass    -> geo_workflow.terrain_reclass.run()
  - eco-evaluate       -> geo_workflow.eco_adapter.run()
  - china-extract/reclass/evaluate/all -> geo_workflow.china_eco.run()（内部按需调 cos_client.py）
  - 公共基础能力       -> geo_workflow.common（锁、JSON/CSV/GeoTIFF 原子写出、网格构建）。
【核心运行流程】1.解析子命令并把普通 print 重定向到 stderr（保障 stdout 纯 JSON）
  → 2.configure_runtime() 自动定位 PROJ/GDAL/CA 证书 → 3.按 pipeline 调度对应模块并加目录锁
  → 4.原子写出 workflow_result.json 并向 stdout 打印含 exit_code(0/1/2) 的结果指针。
"""

from __future__ import annotations

import argparse
import json
import os
import sys
from contextlib import redirect_stdout
from datetime import datetime
from pathlib import Path
from uuid import uuid4


_DLL_HANDLES = []


class Parser(argparse.ArgumentParser):
    def error(self, message: str) -> None:
        self.print_usage(sys.stderr)
        self.exit(1, f"{self.prog}: {message}\n")


def configure_runtime() -> None:
    """自动配置 PROJ_LIB、PROJ_DATA、GDAL_DATA 与纯 ASCII CA 证书路径（兼容便携版与 Conda 源码版）。"""
    from geo_workflow.common import ensure_ascii_ca_bundle, ensure_ascii_runtime_dir

    sys.dont_write_bytecode = True
    os.environ["GDAL_PAM_ENABLED"] = "NO"
    if getattr(sys, "frozen", False):
        base = Path(sys._MEIPASS)
        if os.name == "nt":
            for folder in (base, base / "Library" / "bin"):
                if folder.is_dir():
                    _DLL_HANDLES.append(os.add_dll_directory(str(folder)))
        proj = base / "share" / "proj"
        gdal = base / "share" / "gdal"
        ca = base / "certifi" / "cacert.pem"
        if not (proj / "proj.db").is_file() or not gdal.is_dir() or not ca.is_file():
            raise RuntimeError("便携引擎缺少 PROJ、GDAL 或 CA 证书资源。")
        for key in ("GDAL_DRIVER_PATH", "GDAL_CONFIG_FILE", "PROJ_NETWORK"):
            os.environ.pop(key, None)
        # 在中文安装路径 + Windows GBK 代码页下，GDAL/PROJ/libcurl 读取非 ASCII 环境变量
        # 会触发 rasterio UTF-8 解码崩溃或找不到 proj.db / gdalvrt.xsd，故统一同步至纯 ASCII 公共目录。
        ascii_proj = ensure_ascii_runtime_dir(proj, "proj") or str(proj)
        ascii_gdal = ensure_ascii_runtime_dir(gdal, "gdal") or str(gdal)
        ascii_ca = ensure_ascii_ca_bundle(ca)
        os.environ.update(PROJ_LIB=ascii_proj, PROJ_DATA=ascii_proj, GDAL_DATA=ascii_gdal)
        for key in ("CURL_CA_BUNDLE", "REQUESTS_CA_BUNDLE", "SSL_CERT_FILE"):
            if ascii_ca:
                os.environ[key] = ascii_ca
            else:
                os.environ.pop(key, None)
        try:
            import pyproj.datadir
            pyproj.datadir.set_data_dir(ascii_proj)
        except Exception:
            pass
        return
    gdal = Path(sys.prefix) / "Library" / "share" / "gdal"
    if gdal.is_dir():
        os.environ["GDAL_DATA"] = ensure_ascii_runtime_dir(gdal, "gdal") or str(gdal)
    bundled = Path(sys.prefix) / "Library" / "share" / "proj"
    if (bundled / "proj.db").is_file():
        for key in ("PROJ_LIB", "PROJ_DATA"):
            current = os.environ.get(key)
            if (not current or any(token in current.casefold() for token in ("postgresql", "postgis"))
                    or not (Path(current) / "proj.db").is_file()):
                os.environ[key] = ensure_ascii_runtime_dir(bundled, "proj") or str(bundled)
    # 防止非 ASCII 路径的 CA 环境变量引发 rasterio/GDAL UTF-8 解码崩溃
    for key in ("CURL_CA_BUNDLE", "REQUESTS_CA_BUNDLE", "SSL_CERT_FILE"):
        current = os.environ.get(key)
        if current and not current.isascii():
            ascii_ca = ensure_ascii_ca_bundle(current)
            if ascii_ca:
                os.environ[key] = ascii_ca
            else:
                os.environ.pop(key, None)


def check_environment() -> dict:
    """检查核心 GIS 依赖库与 proj.db，并用北京/四川点位实测 WGS84 -> 中国 Albers 坐标转换探针。"""
    import math
    import platform
    import rasterio
    import pyproj
    import fiona
    import shapely
    from geo_workflow.china_eco import _albers_crs, DEFAULT_ADMIN_GPKG, DEFAULT_RULES_PATH

    portable = getattr(sys, "frozen", False)
    if portable and not (DEFAULT_ADMIN_GPKG.is_file() and DEFAULT_RULES_PATH.is_file()):
        raise RuntimeError("便携引擎缺少行政区或规则文件。")
    proj = os.getenv("PROJ_DATA") or pyproj.datadir.get_data_dir()
    if not (Path(proj) / "proj.db").is_file():
        raise RuntimeError("找不到 proj.db。")
    pyproj.datadir.set_data_dir(proj)
    x, y = pyproj.Transformer.from_crs(4326, _albers_crs(), always_xy=True).transform(105, 30, errcheck=True)
    ok = math.isfinite(x) and abs(x) < 1 and 3e6 < y < 4e6
    return dict(status="success" if ok else "failed", exit_code=0 if ok else 1,
                engine_mode="portable" if portable else "python", python_version=platform.python_version(),
                python_executable=sys.executable, proj_lib=os.getenv("PROJ_LIB") or proj, proj_data=proj,
                gdal_data=os.getenv("GDAL_DATA", ""), rasterio_version=rasterio.__version__,
                pyproj_version=pyproj.__version__, fiona_version=fiona.__version__,
                shapely_version=shapely.__version__, albers_probe_ok=ok)


def build_parser() -> Parser:
    parser = Parser(description="Run a JSON-configured geospatial workflow")
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("check-env", help="Check GIS runtime and China Albers transformation")
    validate = commands.add_parser("validate-grid", help="Build and validate the projected AOI grid")
    validate.add_argument("--config", required=True, type=Path)
    run = commands.add_parser("run", help="Execute a workflow job")
    run.add_argument("--config", required=True, type=Path)
    run.add_argument("--result-out", type=Path)
    ahp = commands.add_parser("ahp", help="Calculate weights and consistency for a 5×5 AHP matrix")
    ahp.add_argument("--matrix", required=True, type=Path)
    cache = commands.add_parser("china-cache", help="Inspect or clear the local China COG tile cache")
    cache.add_argument("--action", choices=("inspect", "clear"), default="inspect")
    cache.add_argument("--cache-dir", type=Path)
    return parser


def _job(path: Path) -> dict:
    from geo_workflow.common import read_json

    config = read_json(path)
    if not isinstance(config, dict):
        raise ValueError("Job configuration must be a JSON object")
    return {**config, "_base_dir": path.resolve().parent}


def _log(message: str) -> None:
    print(f"[INFO] {message}", file=sys.stderr, flush=True)


def _execute(config: dict, result) -> None:
    """按任务配置中的 pipeline 字段集中分发给四个核心业务模块执行。"""
    from geo_workflow import china_eco, eco_adapter, rs_preprocess, terrain_reclass

    if result.pipeline == "rs-preprocess":
        rs_preprocess.run(config, result)
    elif result.pipeline == "terrain-reclass":
        terrain_reclass.run(config, result)
    elif result.pipeline in {"eco-evaluate", "eco", "eco-adapter"}:
        eco_adapter.run(config, result, _log)
    elif result.pipeline in {"china-extract", "china-reclass", "china-evaluate", "china-all"}:
        china_eco.run(result.pipeline, config, result, _log)
    else:
        raise ValueError(f"Unsupported workflow pipeline: {result.pipeline}")


def _run(config_path: Path, requested_out: Path | None) -> tuple[dict, int]:
    from geo_workflow.common import WorkflowResult, job_path, run_lock, safe_name

    default_id = f"{datetime.now():%Y%m%d_%H%M%S}_{uuid4().hex[:8]}"
    result = WorkflowResult("", default_id, Path.cwd() / f"run_{default_id}")
    config_error = None
    try:
        config = _job(config_path)
        result.pipeline = str(config.get("pipeline", "")).lower().replace("_", "-")
        result.run_id = safe_name(str(config.get("run_id") or default_id))
        result.run_dir = job_path(config, config.get("run_dir") or config.get("output_dir")
                                  or f"run_{result.run_id}")
    except Exception as error:
        config_error = error

    result_exists = False
    try:
        with run_lock(result.run_dir):
            try:
                if config_error is not None:
                    raise config_error
                _log(f"Starting {result.pipeline or 'workflow'} ({result.run_id})")
                _execute(config, result)
            except Exception as error:
                from geo_workflow.common import sanitize_remote_error

                safe_msg = sanitize_remote_error(str(error))
                result.errors.append(safe_msg)
                result.finish(2 if result.layers else 1, safe_msg)

            result_out = requested_out.resolve() if requested_out is not None else None
            try:
                if (config_path.resolve() == result.path.resolve()
                        or (result_out and result_out == config_path.resolve())):
                    raise ValueError("Result path resolves to the job configuration")
                if result_out and result_out.suffix.lower() != ".json":
                    raise ValueError("--result-out must name a JSON file")
                result.write(result_out)
            except Exception as error:
                result.errors.append(str(error))
                result.finish(1, f"Cannot write workflow result: {error}")
                if result.path.resolve() != config_path.resolve():
                    result.write()
            result_exists = result.path.is_file() and result.path.resolve() != config_path.resolve()
    except Exception as error:
        result.finish(1, f"Cannot persist workflow result: {error}")

    _log(result.summary)
    return result.pointer(result_exists=result_exists), result.exit_code


def _maybe_reexec_ascii_engine(args) -> int | None:
    """在中文安装路径下执行远程 HTTPS 任务时，自动转交纯 ASCII 副本运行以彻底规避 Windows SChannel/libcurl 路径解码崩溃。"""
    if not getattr(sys, "frozen", False) or os.environ.get("_GAW_ASCII_REEXEC") == "1":
        return None
    if args.command != "run":
        return None
    exe_path = Path(sys.executable).resolve()
    exe_dir = exe_path.parent
    if str(exe_dir).isascii():
        return None
    # 仅在可能触发 /vsicurl/ HTTPS 访问的数据源模式下转交纯 ASCII 副本，离线 local 零拷贝直跑。
    try:
        raw_cfg = json.loads(args.config.resolve().read_text(encoding="utf-8-sig"))
        source_mode = str(raw_cfg.get("source_mode") or "auto").lower()
        pipeline = str(raw_cfg.get("pipeline") or "").lower().replace("_", "-")
        if not pipeline.startswith("china") or source_mode == "local":
            return None
    except Exception:
        return None

    import hashlib
    import shutil
    import subprocess
    from geo_workflow.common import _ascii_stage_roots, ensure_ascii_ca_bundle, ensure_ascii_runtime_dir

    # Compute fast stamp from exe size + _internal file count + china_eco/libcurl sizes
    base = Path(sys._MEIPASS)
    stamp_parts = [f"exe:{exe_path.stat().st_size}", f"base:{sum(1 for _ in base.rglob('*') if _.is_file())}"]
    for rel in ("libcurl.dll", "gdal.dll", "certifi/cacert.pem"):
        p = base / rel
        if p.is_file():
            stamp_parts.append(f"{rel}:{p.stat().st_size}")
    digest = hashlib.sha256("|".join(stamp_parts).encode("ascii")).hexdigest()[:12]
    # Include exe mtime_ns so rebuilds with same size still refresh cleanly
    digest = hashlib.sha256((digest + f":{exe_path.stat().st_mtime_ns}").encode("ascii")).hexdigest()[:12]

    staged_exe: Path | None = None
    for root in _ascii_stage_roots():
        try:
            target = root / f"engine_bin_{digest}"
            marker = target / ".gaw_stamp"
            candidate = target / exe_path.name
            if marker.is_file() and marker.read_text(encoding="ascii", errors="ignore").strip() == digest and candidate.is_file():
                staged_exe = candidate
                break
            root.mkdir(parents=True, exist_ok=True)
            staging = root / f".stage_eng_{os.getpid()}"
            if staging.exists():
                shutil.rmtree(staging, ignore_errors=True)
            shutil.copytree(exe_dir, staging)
            (staging / ".gaw_stamp").write_text(digest, encoding="ascii")
            if target.exists():
                shutil.rmtree(staging, ignore_errors=True)
            else:
                os.replace(staging, target)
            if candidate.is_file() and str(candidate).isascii():
                staged_exe = candidate
                break
        except OSError:
            continue
    if staged_exe is None:
        return None

    # 必须剥离 PyInstaller 父进程注入的 _PYI_* / _MEIPASS* 变量，避免子进程误加载中文原目录的 _internal！
    env = {
        k: v for k, v in os.environ.items()
        if not k.startswith("_PYI_") and not k.upper().startswith("MEIPASS")
        and k.upper() not in {"PYTHONHOME", "PYTHONPATH", "PYTHONUSERBASE"}
    }
    env["_GAW_ASCII_REEXEC"] = "1"
    env["PYTHONUTF8"] = "1"
    env["PYTHONIOENCODING"] = "utf-8"
    ascii_proj = ensure_ascii_runtime_dir(base / "share" / "proj", "proj")
    ascii_gdal = ensure_ascii_runtime_dir(base / "share" / "gdal", "gdal")
    ascii_ca = ensure_ascii_ca_bundle(base / "certifi" / "cacert.pem")
    if ascii_proj:
        env["PROJ_DATA"] = env["PROJ_LIB"] = ascii_proj
    if ascii_gdal:
        env["GDAL_DATA"] = ascii_gdal
    if ascii_ca:
        env["CURL_CA_BUNDLE"] = env["REQUESTS_CA_BUNDLE"] = env["SSL_CERT_FILE"] = ascii_ca

    cmd = [str(staged_exe), "run", "--config", str(args.config.resolve())]
    if args.result_out is not None:
        cmd.extend(["--result-out", str(args.result_out.resolve())])
    proc = subprocess.run(cmd, env=env, cwd=str(staged_exe.parent), stdin=subprocess.DEVNULL, check=False)
    return int(proc.returncode)


def main(argv: list[str] | None = None) -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    args = build_parser().parse_args(argv)
    reexec_code = _maybe_reexec_ascii_engine(args)
    if reexec_code is not None:
        return reexec_code
    try:
        with redirect_stdout(sys.stderr):
            configure_runtime()
            if args.command == "check-env":
                payload = check_environment()
                code = payload["exit_code"]
            elif args.command == "run":
                payload, code = _run(args.config, args.result_out)
            elif args.command == "validate-grid":
                from geo_workflow.common import build_grid

                payload = {"status": "success", "exit_code": 0, **build_grid(_job(args.config)).describe()}
                code = 0
            elif args.command == "china-cache":
                from geo_workflow.china_eco import manage_cache

                payload = {"status": "success", "exit_code": 0, **manage_cache(args.action, args.cache_dir)}
                code = 0
            else:
                from geo_workflow.china_eco import FACTORS as CHINA_FACTORS, compute_china_ahp
                from geo_workflow.common import read_json
                from geo_workflow.eco_adapter import compute_ahp

                raw = read_json(args.matrix)
                config = {"_base_dir": args.matrix.resolve().parent}
                mode = None
                if isinstance(raw, dict):
                    config["eco_engine_dir"] = raw.get("eco_engine_dir")
                    mode = raw.get("mode") or raw.get("pipeline")
                    matrix = raw["matrix"]
                else:
                    matrix = raw
                if mode == "china":
                    ahp_res = compute_china_ahp(matrix, CHINA_FACTORS)
                else:
                    try:
                        ahp_res = compute_ahp(config, matrix)
                    except FileNotFoundError:
                        ahp_res = compute_china_ahp(matrix, CHINA_FACTORS)
                payload = {"status": "success", "exit_code": 0, **ahp_res}
                code = 0
    except Exception as error:
        payload, code = {"status": "failed", "exit_code": 1, "summary": str(error)}, 1
    print(json.dumps(payload, ensure_ascii=False, allow_nan=False), flush=True)
    return code


if __name__ == "__main__":
    raise SystemExit(main())
