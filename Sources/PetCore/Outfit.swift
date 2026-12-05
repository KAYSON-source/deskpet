import CoreGraphics

/// 帽子
package enum HatKind: String, Codable, CaseIterable, Sendable {
    case beanie, cap, party, crown
    package var name: String {
        switch self {
        case .beanie: return "毛线帽"
        case .cap: return "棒球帽"
        case .party: return "派对帽"
        case .crown: return "皇冠"
        }
    }
}

/// 眼镜（要在照片上找到眼睛才戴得上）
package enum GlassesKind: String, Codable, CaseIterable, Sendable {
    case round, shades, heart
    package var name: String {
        switch self {
        case .round: return "圆框眼镜"
        case .shades: return "墨镜"
        case .heart: return "爱心眼镜"
        }
    }
}

/// 脖子上的
package enum NeckKind: String, Codable, CaseIterable, Sendable {
    case scarf, bowtie, bell
    package var name: String {
        switch self {
        case .scarf: return "围巾"
        case .bowtie: return "领结"
        case .bell: return "铃铛项圈"
        }
    }
}

/// 一只桌宠身上戴的东西：帽子、眼镜、脖子上的，各一样或不戴
package struct Outfit: Codable, Equatable, Hashable, Sendable {
    package var hat: HatKind?
    package var glasses: GlassesKind?
    package var neck: NeckKind?

    package init(hat: HatKind? = nil, glasses: GlassesKind? = nil, neck: NeckKind? = nil) {
        self.hat = hat; self.glasses = glasses; self.neck = neck
    }

    package var isEmpty: Bool { hat == nil && glasses == nil && neck == nil }

    /// 一句话：「毛线帽、墨镜」；什么都没戴 = 「没戴东西」
    package var summary: String {
        let parts = [hat?.name, glasses?.name, neck?.name].compactMap { $0 }
        return parts.isEmpty ? "没戴东西" : parts.joined(separator: "、")
    }

    private enum Keys: String, CodingKey { case hat, glasses, neck }

    /// 读不认识的（以后的版本加的新款式）就当没戴，不让整个档案读不出来
    package init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: Keys.self)
        func read<T: RawRepresentable>(_ k: Keys) -> T? where T.RawValue == String {
            guard let s = try? c.decodeIfPresent(String.self, forKey: k) else { return nil }
            return T(rawValue: s)
        }
        hat = read(.hat)
        glasses = read(.glasses)
        neck = read(.neck)
    }

    package func encode(to encoder: Encoder) throws {
        var c = encoder.container(keyedBy: Keys.self)
        try c.encodeIfPresent(hat?.rawValue, forKey: .hat)
        try c.encodeIfPresent(glasses?.rawValue, forKey: .glasses)
        try c.encodeIfPresent(neck?.rawValue, forKey: .neck)
    }
}

/// 照片上五官的位置（像素，左上原点，y 向下），用来把眼镜、帽子、围巾戴准
package struct FaceAnchors: Sendable, Equatable {
    package var leftEye: CGPoint
    package var rightEye: CGPoint
    /// 下巴尖
    package var chin: CGPoint
    /// 脸宽（脸轮廓左右最宽处）
    package var faceWidth: CGFloat

    package init(leftEye: CGPoint, rightEye: CGPoint, chin: CGPoint, faceWidth: CGFloat) {
        self.leftEye = leftEye; self.rightEye = rightEye; self.chin = chin; self.faceWidth = faceWidth
    }

    package var eyeCenter: CGPoint { CGPoint(x: (leftEye.x + rightEye.x) / 2, y: (leftEye.y + rightEye.y) / 2) }
    package var eyeDistance: CGFloat { hypot(rightEye.x - leftEye.x, rightEye.y - leftEye.y) }
    /// 头歪了多少（弧度，图像坐标里从左眼到右眼的角度；y 向下，所以正数 = 往右下歪）
    package var roll: CGFloat { atan2(rightEye.y - leftEye.y, rightEye.x - leftEye.x) }
}
