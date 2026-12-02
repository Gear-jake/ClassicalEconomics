#!/usr/bin/env bash
# 【2026-12-01】输出目录每次换新的：本机沙箱不允许覆盖已存在的文件，固定 OutputDir 会让第二次编译直接
# 报 CS2012 Access denied（bin/panel-v5-chrome 对本进程不可写）。部署走源码式，DLL 只用于编译校验。
OUT="E:/code/new/工程/wb/ClassicalEconomics/build-out/$(date +%Y%m%d-%H%M%S)"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "E:/code/new/工程/wb/ClassicalEconomics/tools/local-city-sdk-build.ps1" -LibsDir "E:/code/new/工程/共用游戏源码/libs" -OutputDir "$OUT"
