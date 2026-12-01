using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Efferent.HL7.V2;

namespace Benchmarks
{
    internal class Program
    {
        internal static readonly string _sampleMessage;
        private static readonly long _timestampFrequency = Stopwatch.Frequency;
        private static readonly long _microsecondsPerSecond = 1_000_000;

        static Program()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            string? dataPath = null;
            while (dir != null)
            {
                var candidate = Path.Combine(dir.FullName, "data", "orm-sample.hl7");
                if (File.Exists(candidate))
                {
                    dataPath = candidate;
                    break;
                }
                dir = dir.Parent;
            }
            _sampleMessage = File.ReadAllText(dataPath!);
        }

        public static void Main(string[] args)
        {
            int threadCount = 1;
            if (args.Length > 0 && int.TryParse(args[0], out int parsed))
            {
                threadCount = parsed;
            }

            if (threadCount <= 1)
            {
                RunSingleThreaded();
            }
            else
            {
                RunMultiThreaded(threadCount);
            }
        }

        private static void RunSingleThreaded()
        {
            var warmupEnd = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < warmupEnd)
            {
                RunOnce(out _, out _, out _);
            }

            int iterations = 0;
            long totalReadUs = 0, totalJsonUs = 0, totalAllUs = 0;
            var sw = Stopwatch.StartNew();
            var runEnd = DateTime.UtcNow.AddSeconds(10);

            while (DateTime.UtcNow < runEnd)
            {
                RunOnce(out long readUs, out long jsonUs, out long totalUs);
                totalReadUs += readUs;
                totalJsonUs += jsonUs;
                totalAllUs += totalUs;
                iterations++;
            }

            sw.Stop();
            PrintResults(1, iterations, sw.Elapsed, totalReadUs, totalJsonUs, totalAllUs);
        }

        private static void RunMultiThreaded(int threadCount)
        {
            var warmupEnd = DateTime.UtcNow.AddSeconds(2);
            Parallel.For(0, threadCount, new ParallelOptions { MaxDegreeOfParallelism = threadCount }, _ =>
            {
                while (DateTime.UtcNow < warmupEnd)
                {
                    RunOnce(out _, out _, out _);
                }
            });

            int totalIterations = 0;
            long totalReadUs = 0, totalJsonUs = 0, totalAllUs = 0;
            var sw = Stopwatch.StartNew();
            var runEnd = DateTime.UtcNow.AddSeconds(10);

            Parallel.For(0, threadCount, new ParallelOptions { MaxDegreeOfParallelism = threadCount }, _ =>
            {
                int localIterations = 0;
                long localReadUs = 0, localJsonUs = 0, localAllUs = 0;

                while (DateTime.UtcNow < runEnd)
                {
                    RunOnce(out long readUs, out long jsonUs, out long totalUs);
                    localReadUs += readUs;
                    localJsonUs += jsonUs;
                    localAllUs += totalUs;
                    localIterations++;
                }

                Interlocked.Add(ref totalIterations, localIterations);
                Interlocked.Add(ref totalReadUs, localReadUs);
                Interlocked.Add(ref totalJsonUs, localJsonUs);
                Interlocked.Add(ref totalAllUs, localAllUs);
            });

            sw.Stop();
            PrintResults(threadCount, totalIterations, sw.Elapsed, totalReadUs, totalJsonUs, totalAllUs);
        }

        private static void PrintResults(int threadCount, int iterations, TimeSpan duration, long totalReadUs, long totalJsonUs, long totalAllUs)
        {
            long totalDurationUs = (long)duration.TotalMilliseconds * 1000;
            double opsPerSec = totalDurationUs > 0 ? (double)iterations * 1_000_000 / totalDurationUs : 0;
            string avgTotalUs = iterations > 0 ? ((double)totalDurationUs / iterations).ToString("F3") : "0.000";
            long phaseSum = totalReadUs + totalJsonUs;
            string avgReadUs = "0.000", avgJsonUs = "0.000";
            if (phaseSum > 0 && iterations > 0)
            {
                double share = (double)totalDurationUs / iterations;
                avgReadUs = (share * ((double)totalReadUs / phaseSum)).ToString("F3");
                avgJsonUs = (share * ((double)totalJsonUs / phaseSum)).ToString("F3");
            }

            Console.WriteLine($"dotnet|parse|{threadCount}|{(long)opsPerSec}|{avgTotalUs}|{avgReadUs}|{avgJsonUs}");
        }

        private static void RunOnce(out long readUs, out long jsonUs, out long totalUs)
        {
            long t0 = Stopwatch.GetTimestamp();

            var msg = new Message(_sampleMessage);
            msg.ParseMessage(true);

            long tAfterRead = Stopwatch.GetTimestamp();

            var patient = new Dictionary<string, string?>
            {
                ["MSH.3"] = msg.GetValue("MSH.3"),
                ["MSH.4"] = msg.GetValue("MSH.4"),
                ["MSH.5"] = msg.GetValue("MSH.5"),
                ["MSH.9"] = msg.GetValue("MSH.9"),
                ["PID.7"] = msg.GetValue("PID.7"),
                ["PID.8"] = msg.GetValue("PID.8"),
                ["PID.5.1"] = msg.GetValue("PID.5.1")
            };

            var json = JsonSerializer.Serialize(patient);

            long tEnd = Stopwatch.GetTimestamp();

            readUs = TimestampToMicroseconds(tAfterRead - t0);
            jsonUs = TimestampToMicroseconds(tEnd - tAfterRead);
            totalUs = readUs + jsonUs;
        }

        private static long TimestampToMicroseconds(long elapsedTicks)
        {
            if (_timestampFrequency <= 0)
            {
                return 0;
            }
            return (elapsedTicks * _microsecondsPerSecond) / _timestampFrequency;
        }
    }
}
