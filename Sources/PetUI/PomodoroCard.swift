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
        phase == .idle ? Tr.s("ui.pomodoroCard.title")
            : paused ? Tr.s("ui.pomodoroCard.summaryPaused", ["阶段": phase.title, "时间": clock])
            : Tr.s("ui.pomodoroCard.summary", ["阶段": phase.title, "时间": clock])
    }
    package var doneText: String {
        doneToday == 0 ? Tr.s("ui.pomodoroCard.noneToday") : Tr.s("ui.pomodoroCard.doneToday", ["个数": "\(doneToday)"])
    }
    /// 开始了之后的小字（面板右边有三个按钮，要短）：「第 2/4 个 · 今天 3 🍅」
    package var progressText: String {
        let fill = ["第几个": "\(roundIndex)", "一轮几个": "\(Pomodoro.roundsPerCycle)", "个数": "\(doneToday)"]
        return doneToday > 0 ? Tr.s("ui.pomodoroCard.progressDone", fill) : Tr.s("ui.pomodoroCard.progress", fill)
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
                    Text(Tr.s("ui.pomodoroCard.title")).font(DP.headline).foregroundStyle(DP.ink)
                } else {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        Text(info.paused ? Tr.s("ui.pomodoroCard.paused") : info.phase.title).font(DP.headline).foregroundStyle(DP.ink)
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
                Button { send(.start) } label: { Text(Tr.s("ui.pomodoroCard.start", ["分钟": "\(info.focusMinutes)"])) }
                    .dpButton(.secondary, size: .small)
                    .fixedSize()
                    .help(Tr.s("ui.pomodoroCard.startHelp"))
            } else {
                HStack(spacing: 6) {
                    if info.paused {
                        DPIconButton("play.fill", help: Tr.s("ui.pomodoroCard.resume"), size: 26) { send(.resume) }
                    } else {
                        DPIconButton("pause.fill", help: Tr.s("ui.pomodoroCard.pause"), size: 26) { send(.pause) }
                    }
                    DPIconButton("forward.end.fill", help: info.phase == .focus ? Tr.s("ui.pomodoroCard.skipFocus") : Tr.s("ui.pomodoroCard.skipBreak"),
                                 size: 26) { send(.skip) }
                    DPIconButton("stop.fill", help: Tr.s("ui.pomodoroCard.stop"), size: 26) { send(.stop) }
                }
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel(info.phase == .idle ? Tr.s("ui.pomodoroCard.a11yIdle", ["完成情况": info.doneText])
                            : Tr.s("ui.pomodoroCard.a11y", ["状态": info.summary, "完成情况": info.doneText]))
    }

    private var tint: DPColor { info.phase.isBreak ? DP.sage : DP.brick }
}
