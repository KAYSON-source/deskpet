import Foundation

/// 韩语助词（多语言 L3）：名字后面的 이/가、은/는、을/를 要看名字最后一个字有没有收音（받침）。
/// 文字表里写 {名字:이/가}，填空时按填进来的名字选：모찌 → 모찌가，사장님 → 사장님이。
/// 前一个是「有收音」用的，后一个是「没有收音」用的（이/가、은/는、을/를、과/와、아/야、이랑/랑、이에요/예요、으로/로）
package enum Josa {
    /// 最后一个字有没有收音；nil = 认不出（汉字、符号……）
    /// rieul：收音是 ㄹ（으로/로 这一对，ㄹ 收音也用 로）
    package static func final(_ word: String) -> (batchim: Bool, rieul: Bool)? {
        let trimmed = word.trimmingCharacters(in: .whitespacesAndNewlines)
            .trimmingCharacters(in: CharacterSet(charactersIn: "\"'“”‘’)]}」』>~!?.…"))   // tr:keep 名字末尾去掉的标点（不是给用户看的字）
        guard let last = trimmed.unicodeScalars.last else { return nil }
        let v = last.value
        if (0xAC00...0xD7A3).contains(v) {          // 韩文音节
            let jong = (v - 0xAC00) % 28
            return (jong != 0, jong == 8)
        }
        if (0x3131...0x314E).contains(v) { return (true, v == 0x3139) }   // 单独的辅音 ㄱ…ㅎ
        if (0x314F...0x3163).contains(v) { return (false, false) }       // 单独的元音
        if let d = Int(String(last)), (0...9).contains(d) {
            // 数字按韩语读法：영 일 이 삼 사 오 육 칠 팔 구
            return ([true, true, false, true, false, false, true, true, true, false][d], d == 1 || d == 7 || d == 8)
        }
        let c = Character(last).lowercased()
        if c.count == 1, let ch = c.first, ch.isASCII, ch.isLetter {
            // 英文名：按最后一个字母大概怎么读（Sam 샘 → 有收音，Mike 마이크 → 没有，Bill 빌 → ㄹ）
            if "aeiouyw".contains(ch) { return (false, false) }
            if ch == "l" { return (true, true) }
            if "mnkpbtdg".contains(ch) { return (true, false) }
            return (false, false)   // r、s、x、z、f、h…… 韩语里一般读成带元音的（스、즈、프）
        }
        return nil
    }

    /// 按名字选助词。pair 是「有收音/没有收音」，比如 "이/가"。认不出就两个都写上：이(가)
    package static func pick(_ word: String, _ pair: String) -> String {
        let forms = pair.split(separator: "/", omittingEmptySubsequences: false).map(String.init)
        guard forms.count == 2 else { return pair }
        let (with, without) = (forms[0], forms[1])
        guard let f = final(word) else {
            return with == "으로" ? "(으)로" : "\(with)(\(without))"
        }
        if with == "으로" { return f.batchim && !f.rieul ? with : without }
        return f.batchim ? with : without
    }
}
