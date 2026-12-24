"""geo_workflow 离线优先地理分析工作流核心包。

【所属模块与职责】汇集遥感预处理、地形重分类、传统生态评价适配器与中国五因子 V2 引擎，
  对外向 workflow_cli.py 暴露统一的 JSON 契约接口。
【上游谁调用本文件】由 engine\\workflow_cli.py 导入本包下各业务子模块。
【本文件向下调用谁】本身仅作包声明，具体计算分布在 common / rs_preprocess / terrain_reclass /
  gee_export / eco_adapter / cos_client / china_eco 七个子模块中。
【核心运行流程】1.workflow_cli.py 导入目标子模块 → 2.子模块复用 common.py 完成网格与原子写出
  → 3.向 WorkflowResult 回填图层路径、统计指标与警告/错误。
"""
