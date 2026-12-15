import AppKit
import PetCore
import PetStage
import PetUI
import PetVoice

// 事件台词本（第 4 阶段 4.4）：开了「会说话」时，后台按人设给桌面上的每只写一本台词（每种事几句），
// 平时发生事件时大脑直接从里面挑。一次只写一只；3 天重写一次，人设、名字、性格、「带具体内容」变了马上重写；
// 写失败了 30 分钟后再试（改了 Key、模型、上限马上再试），一直写不成的旧台词本 7 天后不再用（退回内置台词）。
// 关掉「会说话」立刻不用；桌宠都藏起来时不写

extension AppDelegate {
    /// 写失败了多久以后再试
    static let bookRetryAfter: TimeInterval = 30 * 60

    func bookKey(_ a: PetController) -> String { a.petID?.uuidString ?? "default" }

    func bookFingerprint(_ a: PetController) -> String {
        LineBook.fingerprint(name: a.name, personality: a.personality, persona: a.persona, details: settings.voice.shareDetails)
    }

    /// 启动后：过一会儿检查一次，之后每 10 分钟检查一次
    func startBooks() {
        for a in stage.actors { books[bookKey(a)] = store.loadBook(a.petID) }
        applyBooks()
        let t = Timer(timeInterval: 600, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.refreshBooks() }
        }
        RunLoop.main.add(t, forMode: .common)
        bookTimer = t
        DispatchQueue.main.asyncAfter(deadline: .now() + 15) { [weak self] in self?.refreshBooks() }
    }

    /// 人设、名字、性格、设置变了：稍等一下（连着改好几处只算一次）再看要不要重写
    func scheduleBooks() {
        guard !bookPending else { return }
        bookPending = true
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) { [weak self] in
            guard let self else { return }
            self.bookPending = false
            self.refreshBooks()
        }
    }

    /// 把台词本装到桌面上的每只身上（没开「会说话」、过期了就不装）
    func applyBooks(now: Date = Date()) {
        for a in stage.actors {
            let key = bookKey(a)
            if books[key] == nil, let b = store.loadBook(a.petID) { books[key] = b }
            a.bookDetails = settings.voice.shareDetails
            a.lineBook = settings.voice.on ? books[key].flatMap { $0.isUsable(now: now) ? $0 : nil } : nil
        }
    }

    /// 看看谁的台词本该写了，一次写一只（写完接着看下一只）
    func refreshBooks(now: Date = Date()) {
        applyBooks(now: now)
        refreshSettings()
        // 桌宠都藏起来了：用不上，先不写（不花这个钱）
        guard settings.voice.on, bookTask == nil, booksAuto || !bookForce.isEmpty, !stage.isConcealed else { return }
        for a in stage.actors {
            let key = bookKey(a)
            let forced = bookForce.contains(key)
            if !forced {
                guard booksAuto else { continue }
                if let b = books[key], !b.needsRefresh(now: now, fingerprint: bookFingerprint(a)) { continue }
                if let f = bookFailed[key], now.timeIntervalSince(f.at) < Self.bookRetryAfter { continue }
            }
            writeBook(for: a)
            return
        }
    }

    /// 设置页「现在重写」：桌面上的每只都重写一遍
    func rewriteBooks() {
        bookForce = Set(stage.actors.map(bookKey))
        bookFailed = [:]
        refreshBooks()
    }

    private func writeBook(for a: PetController) {
        let key = bookKey(a)
        let details = settings.voice.shareDetails
        let fp = bookFingerprint(a)
        let system = LineBookPrompt.system(name: a.name, personality: a.personality, persona: a.persona)
        let prompt = LineBookPrompt.request(details: details)
        let bytes = system.utf8.count + prompt.utf8.count + LineBookPrompt.schema.utf8.count
        let picked: VoiceRequest
        switch reserveVoice(bytes: bytes, book: true) {
        case .failure(let e):
            // 没 Key、到上限、本机模型不能用：这一轮谁都写不了，记下原因，过一会儿再试
            for x in stage.actors { bookFailed[bookKey(x)] = (Date(), e.message) }
            bookForce = []
            refreshSettings()
            return
        case .success(let p):
            picked = p
        }
        let author = isTestCopy ? Tr.s("app.voice.engine.fake") : picked.paid.map { "Claude \($0.title)" } ?? Tr.s("app.voice.engine.apple")
        bookWriting = key
        refreshSettings()
        bookTask = Task { [weak self] in
            var result: Result<LineBook, VoiceError>
            do {
                let r = try await picked.engine.write(system: system, prompt: prompt, schema: LineBookPrompt.schema)
                self?.settleVoice(picked, usage: r.usage)
                if let lines = LineBook.parse(r.text, details: details) {
                    result = .success(LineBook(lines: lines, createdAt: Date(), fingerprint: fp, author: author))
                } else {
                    result = .failure(.server(0, Tr.s("app.books.bad_format")))
                }
            } catch {
                self?.settleVoice(picked, usage: VoiceUsage())
                result = .failure(error as? VoiceError ?? .server(0, error.localizedDescription))
            }
            guard let self else { return }
            switch result {
            case .success(let b):
                try? self.store.saveBook(a.petID, b)
                self.books[key] = b
                self.bookFailed[key] = nil
            case .failure(let e):
                self.bookFailed[key] = (Date(), e.message)
            }
            self.bookForce.remove(key)
            self.bookWriting = nil
            self.bookTask = nil
            self.refreshBooks()
        }
    }

    /// 设置页里每只的台词本
    func bookInfos(now: Date = Date()) -> [DPBookInfo] {
        stage.actors.map { a in
            let key = bookKey(a)
            let b = books[key]
            var info = DPBookInfo(id: key, name: a.name)
            if bookWriting == key {
                info.state = .writing
            } else if let f = bookFailed[key] {
                info.state = .failed(f.why)
            }
            if let b {
                info.count = b.count
                info.written = Tr.s("app.books.written_by", ["时间": Self.bookTime(b.createdAt, now: now), "作者": b.author])
                info.usable = b.isUsable(now: now)
                info.sample = Self.bookSample(b, persona: a.persona)
            }
            return info
        }
    }

    /// 「今天 10:32」「昨天 22:10」「12月3日」
    static func bookTime(_ d: Date, now: Date) -> String {
        let c = Calendar.current
        let f = DateFormatter()
        f.locale = Tr.locale
        if c.isDate(d, inSameDayAs: now) { f.dateFormat = Tr.s("app.books.time.today") }
        else if let y = c.date(byAdding: .day, value: -1, to: now), c.isDate(d, inSameDayAs: y) { f.dateFormat = Tr.s("app.books.time.yesterday") }
        else { f.dateFormat = Tr.s("app.books.time.date") }
        return Tr.s("app.books.time.written", ["时间": f.string(from: d)])
    }

    /// 给你看几句（占位符换成例子）
    static func bookSample(_ b: LineBook, persona: PetPersona) -> [String] {
        let example: [LinePlaceholder: String] = [.time: "10:30", .battery: "20%", .app: Tr.s("app.books.sample.app"),
                                                  .file: Tr.s("app.books.sample.file"), .meeting: Tr.s("app.books.sample.meeting")]
        return [LineKey.downloaded, .meetingSoon, .typedLong, .screenshot, .overheated].compactMap { k in
            b.lines[k.rawValue]?.first.map { LineBook.fill($0, example) }
        }
    }
}
