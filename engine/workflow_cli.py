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
        os.environ.update(PROJ_LIB=str(proj), PROJ_DATA=str(proj), GDAL_DATA=str(gdal),
                          CURL_CA_BUNDLE=str(ca), REQUESTS_CA_BUNDLE=str(ca))
        return
    gdal = Path(sys.prefix) / "Library" / "share" / "gdal"
    if gdal.is_dir():
        os.environ["GDAL_DATA"] = str(gdal)
    bundled = Path(sys.prefix) / "Library" / "share" / "proj"
    if (bundled / "proj.db").is_file():
        for key in ("PROJ_LIB", "PROJ_DATA"):
            current = os.environ.get(key)
            if (not current or any(token in current.casefold() for token in ("postgresql", "postgis"))
                    or not (Path(current) / "proj.db").is_file()):
                os.environ[key] = str(bundled)


def check_environment() -> dict:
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
                import re
                safe_msg = re.sub(r"https?://[^\s'\"<>]+", lambda m: m.group(0).split("?", 1)[0], str(error))
                safe_msg = re.sub(r"(q-signature|x-cos-security-token|q-ak|Secret(?:Key|Id)|Secret(?:Key|Id))=[^\s&'\"<>]+", r"\1=***", safe_msg, flags=re.I)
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


def main(argv: list[str] | None = None) -> int:
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8", errors="replace")
    args = build_parser().parse_args(argv)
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
