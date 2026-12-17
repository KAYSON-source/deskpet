# Tufty Mac · T07 首张高清造型补测

对照 [Windows 首轮验收](https://github.com/KAYSON-source/deskpet/blob/b41ce1aca9c6b4f95c03c932f8d06ba7a3c42346/docs/qa/windows-p0-20261217-7a8ac8.md)。Mac 使用原 T07 离线测试样本（512 × 600 JPEG）。在两份源码归档的自测入口增加计时，Release 离屏运行。每次独立进程与测试存档，旧新交替三轮。

完成抠图、修图预览就绪、卫衣造型尚无缓存，从调用 next() 之前开始，以 CACurrentMediaTime 计时。约每 1 ms 检查一次，头框页卫衣图可用且 rendering 为 false 时结束。同步返回耗时包含在总耗时内。旧版生成六张，新版生成一张。这个指标不含选图、抠图或真实显示器呈现延迟。

|源码基线|三轮首图 ms|首图中位 ms|next 同步返回中位 ms|造型数|
|---|---|---:|---:|---:|
|[d1753d9](https://github.com/KAYSON-source/deskpet/commit/d1753d9)|149.209、157.246、145.013|149.209|0.056|6|
|[351e947](https://github.com/KAYSON-source/deskpet/commit/351e947)|141.707、134.723、118.476|134.723|0.037|1|

仅比较同机同图的版本变化。Windows 使用不同 PNG、算法及运行环境，不能比较两端绝对速度。未改产品代码、协议或已安装应用。
