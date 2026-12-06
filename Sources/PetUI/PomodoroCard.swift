import SwiftUI
import PetCore

/// 面板上番茄钟那一块要显示的（App 每半秒填一次）
package struct DPPomodoroInfo: Equatable, Sendable {
    package var phase: Pomodoro.Phase
    /// 剩余时间「18:24」
    package var clock: String
    package var paused: Bool
    package var doneToday: Int
    /// 这一轮第几个（1...4）
    package var roundIndex: Int
    /// 专注多少分钟（按钮上写）
    package var focusMinutes: Int

    package init(_ p: Pomodoro, now: Date) {
        phase = p.phase
        clock = Pomodoro.clock(p.remaining(now: now))
        paused = p.isPaused
        doneToday = p.doneToday(now: now)
        roundIndex = min(Pomodoro.roundsPerCycle, p.round + (p.phase == .focus ? 1 : 0))
        focusMinutes = max(1, Int((p.lengths.focus / 60).rounded()))
    }

    /// 菜单里一行：「专注中 18:24」「休息中 3:10（暂停）」
    package var summary: String {
        phase == .idle ? "番茄钟" : "\(phase.title) \(clock)\(paused ? "（暂停）" : "")"
    }
    package var doneText: String { doneToday == 0 ? "今天还没完成番茄" : "今天完成 \(doneToday) 个 🍅" }
    /// 开始了之后的小字（面板右边有三个按钮，要短）：「第 2/4 个 · 今天 3 🍅」
    package var progressText: String {
        "第 \(roundIndex)/\(Pomodoro.roundsPerCycle) 个" + (doneToday > 0 ? " · 今天 \(doneToday) 🍅" : "")
    }
}

package enum DPPomodoroCommand: Equatable, Sendable { case start, pause, resume, skip, stop }

/// 面板里的番茄钟：没开始时一个「开始专注」按钮；开始了显示剩余时间 + 暂停 / 跳过 / 结束
struct DPPomodoroCard: View {
    let info: DPPomodoroInfo
    let send: (DPPomodoroCommand) -> Void

    var body: some View {
        HStack(spacing: 10) {
            ZStack {
                Circle().fill(tint.opacity(0.16))
                Image(systemName: info.phase.isBreak ? "cup.and.saucer.fill" : "timer")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundStyle(tint)
            }
            .frame(width: 32, height: 32)
            VStack(alignment: .leading, spacing: 2) {
                if info.phase == .idle {
                    Text("番茄钟").font(DP.headline).foregroundStyle(DP.ink)
                } else {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        Text(info.paused ? "暂停中" : info.phase.title).font(DP.headline).foregroundStyle(DP.ink)
                        Text(info.clock).font(DP.text(17, .semibold).monospacedDigit())
                            .foregroundStyle(info.paused ? DP.ink3 : DP.ink)
                    }
                    .lineLimit(1).fixedSize()
                }
                Text(info.phase == .idle ? info.doneText : info.progressText)
                    .font(DP.caption).foregroundStyle(DP.ink3).lineLimit(1)
            }
            Spacer(minLength: 4)
            if info.phase == .idle {
                Button { send(.start) } label: { Text("开始 \(info.focusMinutes) 分钟") }
                    .dpButton(.secondary, size: .small)
                    .fixedSize()
                    .help("开始专注：桌宠会坐到屏幕下角陪你看书，不说话、不乱跑")
            } else {
                HStack(spacing: 6) {
                    if info.paused {
                        DPIconButton("play.fill", help: "继续", size: 26) { send(.resume) }
                    } else {
                        DPIconButton("pause.fill", help: "暂停", size: 26) { send(.pause) }
                    }
                    DPIconButton("forward.end.fill", help: info.phase == .focus ? "跳过这个番茄，直接休息（不算完成）" : "不休息了，开始下一个",
                                 size: 26) { send(.skip) }
                    DPIconButton("stop.fill", help: "结束番茄钟", size: 26) { send(.stop) }
                }
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(info.phase == .idle ? "番茄钟，\(info.doneText)" : "\(info.summary)，\(info.doneText)")
    }

    private var tint: DPColor { info.phase.isBreak ? DP.sage : DP.brick }
}
