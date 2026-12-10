# Mac 格式的存档样本

`mac-data/` 是一份照着 Mac 版存档写法做的数据文件夹（Swift `JSONEncoder`：`.prettyPrinted`、`.sortedKeys`、日期 ISO 8601）：

- 两只桌宠：「阿呆」什么都填了（性格、装扮、人设、修图记录、聊天、台词本、属性）；「我的桌宠」是最老的档案，只有必填项
- `settings.json` 每一项都和默认值不一样，能看出每项是不是真的读对了

以后有了 Mac 那边真的导出的存档，换成真的（去掉照片和聊天内容）再跑一遍。

`mac-pack.tufty` 是照 Mac 版写法做的桌宠包（一行 JSON、键按字母排、base64 里的 / 写成 \/，和 Swift 的 JSONEncoder 一样）。
