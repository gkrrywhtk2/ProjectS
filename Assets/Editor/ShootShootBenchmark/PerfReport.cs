#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ShootShoot.Benchmark
{
    internal struct BenchFrame
    {
        internal int index, active, spawned, hits, areas, casts, collections, renders;
        internal long alloc, spawnBytes, totalMemory, draws, batches, setPass;
        internal double loopMs, intervalMs, spawnMs;
    }

    // Call only after collecting the run. Sorting, formatting and disk I/O do not
    // belong in the sampled frame loop.
    internal static class PerfReport
    {
        const double SlowMs = 1000.0 / 30.0;
        const string RawHeader = "index,active,spawned,hits,areas,casts,collections,renders,alloc,spawnBytes,totalMemory,draws,batches,setPass,loopMs,intervalMs,spawnMs";
        const string SummaryHeader = "scenario,run,frames,meanLoopMs,p50LoopMs,p95LoopMs,p99LoopMs,maxLoopMs,meanIntervalMs,p99IntervalMs,slowIntervalFrames,allocBytesPerFrame,collections,peakActive,spawned,hits,casts,msPerSpawn,bytesPerSpawn,renders,peakTotalMemoryBytes,meanDraws,meanBatches,meanSetPass,meanAreas,slowLoopFrames";
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        static double NearestRank(double[] sorted, int percent) =>
            sorted[(int)Math.Ceiling(sorted.Length * (percent / 100.0)) - 1];

        static string Number(double value) => value.ToString("0.#########", CultureInfo.InvariantCulture);

        static string MeanCounter(BenchFrame[] frames, Func<BenchFrame, long> read)
        {
            // Negative samples mean the recorder was unavailable. Include real
            // zeros in the mean only if the counter reported at least once.
            double sum = 0;
            int count = 0;
            foreach (var frame in frames)
            {
                long value = read(frame);
                if (value < 0) continue;
                sum += value;
                count++;
            }
            return sum > 0 ? Number(sum / count) : "";
        }

        // Median of run statistics, never pool differently sized frame populations.
        internal static void Medians(string directory, string[] cases, int repetitions)
        {
            var rows = File.ReadAllLines(Path.Combine(directory, "summary.csv")).Skip(1).Select(s => s.Split(',')).ToArray();
            using var writer = new StreamWriter(Path.Combine(directory, "medians.csv"), false, Utf8);
            writer.WriteLine(SummaryHeader.Replace(",run,", ",repeats,"));
            foreach (var name in cases)
            {
                var runs = rows.Where(r => r[0] == name).ToArray();
                if (runs.Length != repetitions) throw new InvalidDataException("Incomplete scenario " + name);
                var values = new string[runs[0].Length];
                values[0] = name; values[1] = Number(repetitions);
                for (int i = 2; i < values.Length; i++)
                {
                    if (runs.Any(r => r[i].Length == 0)) continue;
                    var series = runs.Select(r => double.Parse(r[i], CultureInfo.InvariantCulture)).OrderBy(x => x).ToArray();
                    values[i] = Number((series[(repetitions-1)/2] + series[repetitions/2])/2);
                }
                writer.WriteLine(string.Join(",", values));
            }
        }

        internal static void Write(string directory, string scenario, int run, BenchFrame[] frames)
        {
            if (frames == null || frames.Length == 0) throw new ArgumentException("No measured frames.", nameof(frames));
            if (run < 1) throw new ArgumentOutOfRangeException(nameof(run));
            if (string.IsNullOrWhiteSpace(scenario) || scenario.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || scenario.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                throw new ArgumentException("Expected a simple scenario name.", nameof(scenario));

            var loops = frames.Select(f => f.loopMs).OrderBy(v => v).ToArray();
            var intervals = frames.Select(f => f.intervalMs).OrderBy(v => v).ToArray();
            long spawned = frames.Sum(f => (long)f.spawned);
            long peak = frames.Max(f => f.totalMemory);
            string[] summary =
            {
                scenario, Number(run), Number(frames.Length),
                Number(loops.Average()), Number(NearestRank(loops, 50)), Number(NearestRank(loops, 95)),
                Number(NearestRank(loops, 99)), Number(loops[loops.Length - 1]),
                Number(intervals.Average()), Number(NearestRank(intervals, 99)), Number(intervals.Count(v => v > SlowMs)),
                Number(frames.Average(f => f.alloc)), Number(frames.Sum(f => (long)f.collections)),
                Number(frames.Max(f => f.active)), Number(spawned), Number(frames.Sum(f => (long)f.hits)),
                Number(frames.Sum(f => (long)f.casts)),
                spawned > 0 ? Number(frames.Sum(f => f.spawnMs) / spawned) : "",
                spawned > 0 ? Number(frames.Sum(f => f.spawnBytes) / (double)spawned) : "",
                Number(frames.Sum(f => (long)f.renders)), peak > 0 ? Number(peak) : "",
                MeanCounter(frames, f => f.draws), MeanCounter(frames, f => f.batches), MeanCounter(frames, f => f.setPass),
                Number(frames.Average(f => f.areas)), Number(loops.Count(v => v > SlowMs))
            };

            Directory.CreateDirectory(directory);
            string raw = Path.Combine(directory, scenario + "-" + Number(run) + ".csv");
            using (var file = new FileStream(raw, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(file, Utf8))
            {
                writer.WriteLine(RawHeader);
                foreach (var f in frames)
                    writer.WriteLine(FormattableString.Invariant($"{f.index},{f.active},{f.spawned},{f.hits},{f.areas},{f.casts},{f.collections},{f.renders},{f.alloc},{f.spawnBytes},{f.totalMemory},{f.draws},{f.batches},{f.setPass},{f.loopMs:R},{f.intervalMs:R},{f.spawnMs:R}"));
            }
            using (var file = new FileStream(Path.Combine(directory, "summary.csv"), FileMode.Append, FileAccess.Write))
            using (var writer = new StreamWriter(file, Utf8))
            {
                if (file.Length == 0) writer.WriteLine(SummaryHeader);
                writer.WriteLine(string.Join(",", summary));
            }
        }
    }
}
#endif
