# Tufty 下载页（7.6；三种语言是多语言 L5）

静态网页，不用服务器。三种语言各一页：中文 `index.html`、英语 `en/index.html`、韩语 `ko/index.html`，右上角能切换。
第一次打开中文页、浏览器又不是中文时，会自动跳到英语或韩语页；自己点过切换就记住，不再自动跳。

- **改字**：改 `text/<语言>/site.json`（和 App 的文字表放在一起，键都以 `site.` 开头）
- **改样子**：改 `page.html`（模板，`{{键}}` 是要填的字）
- 改完跑一次 `python3 site/build.py`，三页一起重新生成。单元测试会用 `--check` 检查三页是不是最新的、每种语言的键齐不齐
- `img/`：团子的几个姿势（`Tufty --render-site-art <目录>` 画的，全是默认团子，不用任何人的照片）和 App 图标。
  画进图里有字的两张（`file.png` 文件名、`sign.png` 会议牌）每种语言一份：中文在 `img/`，英语在 `img/en/`，韩语在 `img/ko/`
  （`TUFTY_LANG=en Tufty --render-site-art <目录>` 画英语的）
- 没有外部字体、没有统计脚本，打开页面不会向别的网站发请求
- 下载按钮指向 `downloads/Tufty-1.0.dmg`：发 1.0 时（7.7）把安装包放到这里，或者改成 GitHub Releases 的地址
- 本机预览：在 `site/` 里跑 `python3 -m http.server`，浏览器打开 http://127.0.0.1:8000/
