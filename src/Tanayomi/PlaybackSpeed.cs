namespace Tanayomi;

/// <summary>Bounded mono PCM16 WSOLA time stretching; the sample rate and pitch stay unchanged.</summary>
public static class PlaybackSpeed
{
    public static ReadOnlyMemory<short> Apply(ReadOnlyMemory<short> samples, int sampleRate, int speedPercent,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (speedPercent is < 50 or > 200) throw new ArgumentOutOfRangeException(nameof(speedPercent));
        if (sampleRate is < 8000 or > 192000 || samples.Length < 1 || samples.Length > sampleRate * 60)
            throw new ArgumentOutOfRangeException(nameof(samples));
        if (speedPercent == 100) return samples;
        var input = samples.Span;
        var result = new short[checked((int)(((long)input.Length * 100 + speedPercent / 2) / speedPercent))];
        // 20 ms overlap, 40 ms grains, and an 8 ms alignment search. Search
        // follows the absolute time map so alignment errors cannot accumulate.
        var hop = Math.Max(1, sampleRate / 50);
        var frame = hop * 2;
        var search = sampleRate / 125;
        input[..Math.Min(input.Length, Math.Min(frame, result.Length))].CopyTo(result);
        for (var position = hop; position < result.Length; position += hop)
        {
            ct.ThrowIfCancellationRequested();
            var ideal = (int)((long)position * speedPercent / 100);
            var maximum = Math.Max(0, input.Length - frame);
            var first = Math.Clamp(ideal - search, 0, maximum);
            var last = Math.Clamp(ideal + search, 0, maximum);
            var best = Math.Clamp(ideal, 0, maximum);
            var bestScore = double.NegativeInfinity;
            var overlap = Math.Min(hop, result.Length - position);
            var stride = Math.Max(1, sampleRate / 8000);
            for (var candidate = first; candidate <= last; candidate += stride)
            {
                double dot = 0, left = 0, right = 0;
                for (var i = 0; i < overlap && candidate + i < input.Length; i += stride)
                {
                    double a = result[position + i], b = input[candidate + i];
                    dot += a * b; left += a * a; right += b * b;
                }
                // Prefer the mapped position for silence, retaining punctuation pauses.
                var score = left * right > 1 ? dot / Math.Sqrt(left * right) : 0;
                score -= Math.Abs(candidate - ideal) * 1e-9;
                if (score > bestScore) { bestScore = score; best = candidate; }
            }
            for (var i = 0; i < frame && position + i < result.Length; i++)
            {
                var value = best + i < input.Length ? input[best + i] : (short)0;
                if (i < hop)
                {
                    var weight = (double)i / hop;
                    value = (short)Math.Clamp(Math.Round(result[position + i] * (1 - weight) + value * weight), short.MinValue, short.MaxValue);
                }
                result[position + i] = value;
            }
        }
        ct.ThrowIfCancellationRequested();
        return result;
    }
}
