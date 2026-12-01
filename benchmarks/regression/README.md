Set of general benchmarks for testing both different SDK versions, and also looking for improvements

## How to run

```bash
dotnet run -c Release
```

To run a specific benchmark:

```bash
dotnet run -c Release -- --filter '*Serialize*'
dotnet run -c Release -- --filter '*ParseMessage*'
```

## Baseline comparison

Each benchmark suite defines two jobs:

- **NuGet** (baseline) — runs against the published NuGet package
- **Local** — runs against the local source tree

This is controlled by the nuget package version in in `Benchmarks.csproj`:


## What is being measured

### SerializeBench

Measures `Encode()` throughput during serialization. The main improvement is a fast-path in `HL7Encoding.Encode()`: `IndexOfAny` checks upfront whether the value contains any characters that need escaping, skipping the full scan when none are found. The special-character array is also cached and only rebuilt when a delimiter property changes (dirty flag).

### ParseMessageBench

Measures parse + field access throughput. Exercises both 2-component (`Segment.Field`) and 3-component (`Segment.Field.Component`) query paths, plus segment occurrence indexing (`NTE[1].3`).

## Recent results

The following results compares version 4.0.0 (Local) versus 3.8.1 (Nuget)

| Method                         | Job   | Mean      |  Ratio | Gen0    | Gen1   | Allocated | Alloc Ratio |
|------------------------------- |------ |----------:|-------:|--------:|-------:|----------:|------------:|
| ParseMessageAndGetValues 4.0.0 | Local |  2.759 us |  0.10  |  1.8311 | 0.0916 |  14.97 KB |        0.13 |
| ParseMessageAndGetValues 3.8.1 | NuGet | 27.571 us |**1.00**| 14.4958 | 2.1362 | 118.41 KB |        1.00 |
|                                |       |           |        |         |        |           |             |
| SerializeMessage_Sync 4.0.0    | Local | 1.756 us  |  0.36  | 0.7744  | 0.0076 |   6.33 KB |        0.71 |
| SerializeMessage_Sync 3.8.1    | NuGet | 4.877 us  |**1.00**| 1.0910  | 0.0076 |   8.95 KB |        1.00 |
|                                |       |           |        |         |        |           |             |
| SerializeMessage_Async 4.0.0   | Local | 1.935 us  |  0.28  | 1.2627  | 0.0381 |  10.32 KB |        0.99 |
| SerializeMessage_Async 3.8.1   | NuGet | 7.001 us  |**1.00**| 1.2665  | 0.0229 |  10.38 KB |        1.00 |
