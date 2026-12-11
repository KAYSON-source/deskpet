import Foundation
import Security
import PetCore

// API Key 存在哪：系统钥匙串（只有 Tufty 自己读得到，不写进设置文件）。
// 自测、数据副本用内存里的（不碰你的钥匙串）

package protocol KeyStore: AnyObject {
    func read() -> String?
    func save(_ key: String) -> Bool
    func delete()
    /// 设置页显示用：「sk-ant-…1a2b」；nil = 没存
    func masked() -> String?
}

package extension KeyStore {
    func masked() -> String? { read().map(KeyMask.mask) }
}

package enum KeyMask {
    package static func mask(_ key: String) -> String {
        let k = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard k.count > 12 else { return Tr.s("engine.key.saved") }
        let head = k.hasPrefix("sk-ant-") ? "sk-ant-" : String(k.prefix(4))
        return head + "…" + k.suffix(4)
    }

    /// 粘贴进来的 Key 整理一下：去空白、换行；看起来不像 Key 就是 nil
    package static func clean(_ raw: String) -> String? {
        let k = raw.filter { !$0.isWhitespace }
        guard k.count >= 20, k.count <= 300, k.allSatisfy({ $0.isASCII }) else { return nil }
        return k
    }
}

/// 系统钥匙串
package final class KeychainKeyStore: KeyStore {
    let service: String, account: String

    package init(service: String = "local.deskpet.app.claude-api-key", account: String = "default") {
        self.service = service; self.account = account
    }

    private var query: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: service,
         kSecAttrAccount as String: account]
    }

    package func read() -> String? {
        var q = query
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let d = out as? Data else { return nil }
        return String(data: d, encoding: .utf8)
    }

    /// 只看「有没有、头尾是什么」：读的是条目的说明（存的时候写进去的头尾），不读 Key 本身，
    /// 所以打开设置页不会弹钥匙串的授权框
    package func masked() -> String? {
        var q = query
        q[kSecReturnAttributes as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess else { return nil }
        let comment = (out as? [String: Any])?[kSecAttrComment as String] as? String
        return comment?.isEmpty == false ? comment : Tr.s("engine.key.saved")
    }

    package func save(_ key: String) -> Bool {
        let data = Data(key.utf8)
        let mask = KeyMask.mask(key)
        let update = SecItemUpdate(query as CFDictionary,
                                   [kSecValueData as String: data, kSecAttrComment as String: mask] as CFDictionary)
        if update == errSecSuccess { return true }
        var add = query
        add[kSecValueData as String] = data
        add[kSecAttrComment as String] = mask
        add[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        add[kSecAttrLabel as String] = Tr.s("engine.key.keychain_label")
        return SecItemAdd(add as CFDictionary, nil) == errSecSuccess
    }

    package func delete() { SecItemDelete(query as CFDictionary) }
}

/// 内存里的（自测、数据副本）
package final class MemoryKeyStore: KeyStore {
    private var key: String?
    package init(_ key: String? = nil) { self.key = key }
    package func read() -> String? { key }
    package func save(_ key: String) -> Bool { self.key = key; return true }
    package func delete() { key = nil }
}
