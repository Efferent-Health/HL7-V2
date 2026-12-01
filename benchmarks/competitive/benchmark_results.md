# Competitive benchmark: HL7 Libraries
Generated: 2026-11-30 00:33:15 -05
Host: Darwin arm64

## Setup
- **Elixir (elixir_hl7)**: https://github.com/HCA-Healthcare/elixir-hl7 (Hex: elixir_hl7 ~> 0.12)
  - Wall-clock timing loop (no benchmark library) | Scenario: parse + JSON serialize
- **.NET (HL7-V2)**: https://github.com/Efferent-Health/HL7-V2 (HL7-V2 = 4.0.0-beta3)
  - High-resolution Stopwatch timing (no benchmark library) | Scenario: parse + JSON serialize
- **Python (python-hl7)**: https://pypi.org/project/hl7/ (hl7 >= 0.4.3)
  - time.perf_counter() timing (no benchmark library) | Scenario: parse + JSON serialize
  - Discarded: hl7apy - too slow
- **Java (hl7lib)**: https://github.com/dellroad/hl7lib (Maven: org.dellroad:hl7lib:1.3.3)
  - System.nanoTime() timing (no benchmark library) | Scenario: parse + JSON serialize | Note: hl7lib uses 0-based field arrays (MSH fields shifted by one; MSH.9 returns first component only)
  - Discarded: HAPI - too slow

## Results

### Measurement Method
- Each library is benchmarked for 10 seconds of timed execution (after a 2-second warmup).
- **Throughput (ops/sec)** = total completed parse+serialize operations / elapsed wall-clock time.
- **Total µs** = elapsed wall-clock time / operations completed, so it goes DOWN with more threads.
- **Read / JSON µs** = each phase's per-operation cost measured by accumulating per-operation timings,
  then split proportionally so that Read µs + JSON µs = Total µs always holds.
- **Total µs = Read µs + JSON µs** by construction, so the columns always add up.

| Library | Threads | Throughput (ops/sec) | Total µs | Read µs | JSON µs |
|---------|---------|----------------------|----------|---------|---------|
| Elixir (elixir_hl7) | 1 | 80,617 | 12.404 | 8.919 | 3.485 |
| Elixir (elixir_hl7) | 4 | 362,371 | 2.760 | 2.147 | 0.613 |
| .NET (HL7-V2) | 1 | 614,039 | 1.629 | 0.034 | 1.595 |
| .NET (HL7-V2) | 4 | 1,760,245 | 0.568 | 0.053 | 0.515 |
| Python (python-hl7) | 1 | 4,234 | 236.157 | 217.882 | 18.274 |
| Python (python-hl7) | 4 | 4,202 | 237.941 | 221.400 | 16.541 |
| Java (hl7lib) | 1 | 146,358 | 6.833 | 5.803 | 1.029 |
| Java (hl7lib) | 4 | 499,788 | 2.001 | 1.665 | 0.335 |

**Throughput winner: .NET (HL7-V2) 4-threaded**
