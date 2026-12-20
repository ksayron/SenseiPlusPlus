namespace Sensei.Modules.Learning.Application;

public static class StreamDecoder
{
    public static PracticeDefinition Definition(string locale)
    {
        string L(string ru, string en) => locale == "ru" ? ru : en;
        return new("stream-frames", 2, "stream-frames-1", "network-foundations-framing",
            L("Где заканчивается кадр?", "Where does a frame end?"), L("Почини декодер потока, в котором сообщения приходят частями или склеиваются.", "Repair a stream decoder when messages fragment or arrive together."), "lab", null, [], [],
            [new("intro", "choice", "learning", L("Перед стартом", "Before you start"),
                L("В буфере «3ab». Сколько сообщений можно отдать?", "Buffer: “3ab”. How many frames are ready?"), [new("o0", L("1", "1")), new("o1", L("0", "0")), new("o2", L("3", "3"))], "o1",
                L("Входит ли заголовок длины в полезную нагрузку?", "Does the length include the header?"), L("0", "0")),
             new("stream-frames-v1", "stream-frames-policy", "transfer", L("Где заканчивается кадр?", "Where does a frame end?"),
                L("Протокол: одна цифра длины полезной нагрузки, затем указанное число ASCII-символов. 0 — пустое сообщение. Границы чтения произвольны. Выдай все завершённые сообщения по порядку сразу после каждого чтения. При EOF сообщи об обрыве, не выдавая хвост.", "Protocol: one length digit, then exactly that many ASCII characters. Zero is an empty message. Reads have arbitrary boundaries. Emit all complete frames in order after each read. At EOF report an incomplete frame without emitting its tail."), [], "stream-frames-v1", L("Входит ли заголовок длины в полезную нагрузку?", "Does the length include the header?"), L("Накапливай байты между чтениями. Пока есть полный кадр из 1 + N байтов, отдай N байтов и убери кадр. Остаток на EOF — незавершённое сообщение.", "Keep bytes across reads. While 1 + N bytes are available, emit N payload bytes and consume the frame. Leftover bytes at EOF signal truncation."))]);
    }

    public sealed record Trial(string Case, string[] Trace, bool Passed);
    public static Trial[] Run(string? source, bool assess)
    {
        var p = (source ?? "").Split('|');
        if (p.Length != 3 ||
            p[0] is not ("drop" or "keep" or "byte") ||
            p[1] is not ("once" or "loop") ||
            p[2] is not ("ignore" or "emit" or "error"))
            throw new ArgumentException("invalid_plan");
        Trial Read(string input)
        {
            string pending = "", raw = "";
            var trace = new List<string>();
            var frames = new List<string>();
            bool ok = true;
            foreach (var chunk in input.Split('/'))
            {
                raw += chunk;
                if (p[0] == "drop") pending = "";
                foreach (string part in p[0] == "byte" ? chunk.Select(c => c.ToString()) : new[]{chunk})
                {
                    pending += part;
                    while (pending.Length > 0 && char.IsAsciiDigit(pending[0]))
                    {
                        int n = pending[0] - '0';
                        if (pending.Length < n+1) break;
                        frames.Add("[" + pending.Substring(1,n) + "]");
                        pending = pending[(n+1)..];
                        if (p[1] == "once") break;
                    }
                }
                int i = 0;
                var expected = new List<string>();
                while (i < raw.Length && i + (raw[i]-'0') < raw.Length)
                {
                    int n = raw[i++] - '0';
                    expected.Add("[" + raw.Substring(i,n) + "]");
                    i += n;
                }
                ok &= frames.SequenceEqual(expected);
                trace.Add($"Read({chunk}) → {string.Concat(frames)} / {string.Concat(expected)} · buffer [{pending}]");
                if (raw.Length == input.Replace("/","").Length)
                {
                    string actual = pending.Length == 0 || p[2]=="ignore" ? "OK" : p[2]=="error" ? "TRUNCATED" : "EMIT";
                    string target = i < raw.Length ? "TRUNCATED" : "OK";
                    trace.Add($"EOF {actual} / {target}");
                    ok &= actual == target;
                }
            }
            return new(input, trace.ToArray(), ok);
        }
        Trial[] sample = [Read("3a/bc"), Read("1x2yz"), Read("1x3ab")];
        return assess ? [..sample, Read("0/20101x"), Read("3/1/2/32/4"), Read("001a0")] : sample;
    }
}
