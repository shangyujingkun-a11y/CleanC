# 图标源文件

`..\CleanC.ico` 就是由这里的脚本生成的。想改颜色/形状时改 `gen_icon.py` 里的配色常量
（`build_master` 中的 `bright` 分支：`tile` 渐变、`c_col` 字色、`spark_col` 星芒色），
然后在本目录运行：

```powershell
uv run --with pillow python build_ico.py
```

脚本会把新的 `CleanC.ico` 写到上一级目录（portable\CleanC.ico），并刷新这里的
`master_final.png` 预览（2048px）。之后照常跑 `..\update.ps1` 重新打包嵌入即可。

- 16 / 20 / 24 px 用无星芒版本，小尺寸下 C 更干净
- 32 px 以上带金色四角星芒（`sparkle`）
- 32bpp DIB 帧（16–128）+ PNG 帧（256），兼容 Windows 和 PS2EXE 的 `/win32icon`
- `gen_icon.py` 里还有 `dark`、`teal` 两套没采用的配色备选
