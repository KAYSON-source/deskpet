import Foundation

// 用法：swift run MacAnswers <题目文件夹> <答案文件夹>
// 读 questions/<类>.json，用 Mac 版的代码一道道做，写 answers/<类>.txt

let args = CommandLine.arguments
guard args.count == 3 else {
    FileHandle.standardError.write(Data("用法：MacAnswers <题目文件夹> <答案文件夹>\n".utf8))
    exit(2)
}
let questions = URL(fileURLWithPath: args[1]), answers = URL(fileURLWithPath: args[2])
try FileManager.default.createDirectory(at: answers, withIntermediateDirectories: true)

for area in ["brain", "dispatch", "pomodoro", "text"] {
    let data = try Data(contentsOf: questions.appendingPathComponent(area + ".json"))
    let root = try JSONSerialization.jsonObject(with: data) as! [String: Any]
    let cases = root["cases"] as! [[String: Any]]
    let text = Runners.run(area, cases)
    try Data(text.utf8).write(to: answers.appendingPathComponent(area + ".txt"))
    print("\(area)：\(cases.count) 道")
}
