#!/usr/bin/env bash
set -euo pipefail
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ELIXIR_DIR="$ROOT_DIR/elixir-benchmark"
DOTNET_DIR="$ROOT_DIR/dotnet-benchmark"
DOTNET_DLL="$DOTNET_DIR/bin/Release/net10.0/Benchmarks.dll"
PYTHON_DIR="$ROOT_DIR/python-benchmark"
JAVA_DIR="$ROOT_DIR/java-benchmark"
RESULTS_FILE="$ROOT_DIR/benchmark_results.md"

# Detect the HL7-V2 NuGet package version from Benchmarks.csproj.
HL7_VERSION="$(grep 'Include="HL7-V2"' "$DOTNET_DIR/Benchmarks.csproj" | grep -o 'Version="[^"]*"' | head -n1 | sed 's/Version="//;s/"//')"
if [[ -z "$HL7_VERSION" ]]; then
    HL7_VERSION="unknown"
fi

# Print a line to both stdout and the results file.
print_report() {
    echo "$1"
    echo "$1" >> "$RESULTS_FILE"
}

run_elixir_benchmark() {
    local threads="$1"
    local out
    out="$(cd "$ELIXIR_DIR" && MIX_ENV=dev mix deps.get 2>&1 && MIX_ENV=dev mix run benchmark.exs -- "$threads" 2>&1)" || { echo "[elixir] ERROR ($threads threads)" >&2; echo "$out" >&2; return 1; }
    local line
    line="$(echo "$out" | grep '^elixir|' | head -n1)" || true
    [[ -z "$line" ]] && { echo "[elixir] ERROR: no output row ($threads threads)" >&2; echo "$out" >&2; return 1; }
    echo "$line"
}

run_dotnet_benchmark() {
    local threads="$1"
    local out
    out="$(dotnet "$DOTNET_DLL" "$threads" 2>&1)" || { echo "[dotnet] ERROR ($threads threads)" >&2; echo "$out" >&2; return 1; }
    local line
    line="$(echo "$out" | grep '^dotnet|' | head -n1)" || true
    [[ -z "$line" ]] && { echo "[dotnet] ERROR: no output row ($threads threads)" >&2; echo "$out" >&2; return 1; }
    echo "$line"
}

run_python_benchmark() {
    local threads="$1"
    local out
    out="$(cd "$PYTHON_DIR" && pip install -q -r requirements.txt 2>&1 && python3 benchmark.py "$threads" 2>&1)" || { echo "[python] ERROR ($threads threads)" >&2; echo "$out" >&2; return 1; }
    local line
    line="$(echo "$out" | grep '^python|' | head -n1)" || true
    [[ -z "$line" ]] && { echo "[python] ERROR: no output row ($threads threads)" >&2; echo "$out" >&2; return 1; }
    echo "$line"
}

run_java_benchmark() {
    local threads="$1"
    local out
    out="$(cd "$JAVA_DIR" && CP=".:lib/hl7lib-1.3.3.jar:lib/dellroad-stuff-main-2.2.3.jar:lib/slf4j-api-2.0.17.jar" && javac -cp "$CP" -d . benchmark.java 2>&1 && java -cp "$CP" benchmark "$threads" 2>&1)" || { echo "[java] ERROR ($threads threads)" >&2; echo "$out" >&2; return 1; }
    local line
    line="$(echo "$out" | grep '^java|' | head -n1)" || true
    [[ -z "$line" ]] && { echo "[java] ERROR: no output row ($threads threads)" >&2; echo "$out" >&2; return 1; }
    echo "$line"
}

main() {
    # Refresh NuGet client state once so the latest HL7-V2 package version is
    # resolved (e.g. 4.0.0-beta2) instead of a stale cached copy. Output goes to
    # stderr so it does not pollute command substitution results.
    (cd "$DOTNET_DIR" && dotnet nuget locals all --clear >&2 && dotnet restore --force --source https://api.nuget.org/v3/index.json >&2)

    (cd "$DOTNET_DIR" && dotnet build -c Release >&2)

    local elixir_1t_row elixir_4t_row dotnet_1t_row dotnet_4t_row python_1t_row python_4t_row java_1t_row java_4t_row
    elixir_1t_row="$(run_elixir_benchmark 1)"
    elixir_4t_row="$(run_elixir_benchmark 4)"
    dotnet_1t_row="$(run_dotnet_benchmark 1)"
    dotnet_4t_row="$(run_dotnet_benchmark 4)"
    python_1t_row="$(run_python_benchmark 1)"
    python_4t_row="$(run_python_benchmark 4)"
    java_1t_row="$(run_java_benchmark 1)"
    java_4t_row="$(run_java_benchmark 4)"

    local elixir_1t_ops elixir_1t_elapsed
    local elixir_4t_ops elixir_4t_elapsed
    local dotnet_1t_ops dotnet_1t_elapsed
    local dotnet_4t_ops dotnet_4t_elapsed
    local python_1t_ops python_1t_elapsed
    local python_4t_ops python_4t_elapsed

    # elixir/dotnet output: {lang}|parse|{threadCount}|{ops}|{avgTotalUs}|{avgReadUs}|{avgJsonUs}
    elixir_1t_ops="$(echo "$elixir_1t_row" | cut -d'|' -f4)"
    elixir_1t_total_us="$(echo "$elixir_1t_row" | cut -d'|' -f5)"
    elixir_1t_read_us="$(echo "$elixir_1t_row" | cut -d'|' -f6)"
    elixir_1t_json_us="$(echo "$elixir_1t_row" | cut -d'|' -f7)"

    elixir_4t_ops="$(echo "$elixir_4t_row" | cut -d'|' -f4)"
    elixir_4t_total_us="$(echo "$elixir_4t_row" | cut -d'|' -f5)"
    elixir_4t_read_us="$(echo "$elixir_4t_row" | cut -d'|' -f6)"
    elixir_4t_json_us="$(echo "$elixir_4t_row" | cut -d'|' -f7)"

    # dotnet output: dotnet|parse|{threadCount}|{ops}|{avgTotalUs}|{avgReadUs}|{avgJsonUs}
    dotnet_1t_ops="$(echo "$dotnet_1t_row" | cut -d'|' -f4)"
    dotnet_1t_total_us="$(echo "$dotnet_1t_row" | cut -d'|' -f5)"
    dotnet_1t_read_us="$(echo "$dotnet_1t_row" | cut -d'|' -f6)"
    dotnet_1t_json_us="$(echo "$dotnet_1t_row" | cut -d'|' -f7)"

    dotnet_4t_ops="$(echo "$dotnet_4t_row" | cut -d'|' -f4)"
    dotnet_4t_total_us="$(echo "$dotnet_4t_row" | cut -d'|' -f5)"
    dotnet_4t_read_us="$(echo "$dotnet_4t_row" | cut -d'|' -f6)"
    dotnet_4t_json_us="$(echo "$dotnet_4t_row" | cut -d'|' -f7)"

    # python output: python|parse|{threadCount}|{ops}|{avgTotalUs}|{avgReadUs}|{avgJsonUs}
    python_1t_ops="$(echo "$python_1t_row" | cut -d'|' -f4)"
    python_1t_total_us="$(echo "$python_1t_row" | cut -d'|' -f5)"
    python_1t_read_us="$(echo "$python_1t_row" | cut -d'|' -f6)"
    python_1t_json_us="$(echo "$python_1t_row" | cut -d'|' -f7)"

    python_4t_ops="$(echo "$python_4t_row" | cut -d'|' -f4)"
    python_4t_total_us="$(echo "$python_4t_row" | cut -d'|' -f5)"
    python_4t_read_us="$(echo "$python_4t_row" | cut -d'|' -f6)"
    python_4t_json_us="$(echo "$python_4t_row" | cut -d'|' -f7)"

    # java output: java|parse|{threadCount}|{ops}|{avgTotalUs}|{avgReadUs}|{avgJsonUs}
    java_1t_ops="$(echo "$java_1t_row" | cut -d'|' -f4)"
    java_1t_total_us="$(echo "$java_1t_row" | cut -d'|' -f5)"
    java_1t_read_us="$(echo "$java_1t_row" | cut -d'|' -f6)"
    java_1t_json_us="$(echo "$java_1t_row" | cut -d'|' -f7)"

    java_4t_ops="$(echo "$java_4t_row" | cut -d'|' -f4)"
    java_4t_total_us="$(echo "$java_4t_row" | cut -d'|' -f5)"
    java_4t_read_us="$(echo "$java_4t_row" | cut -d'|' -f6)"
    java_4t_json_us="$(echo "$java_4t_row" | cut -d'|' -f7)"

    local elixir_1t_fmt elixir_4t_fmt dotnet_1t_fmt dotnet_4t_fmt python_1t_fmt python_4t_fmt java_1t_fmt java_4t_fmt winner
    elixir_1t_fmt="$(python3 -c "print(f'{int($elixir_1t_ops):,}')")"
    elixir_4t_fmt="$(python3 -c "print(f'{int($elixir_4t_ops):,}')")"
    dotnet_1t_fmt="$(python3 -c "print(f'{int($dotnet_1t_ops):,}')")"
    dotnet_4t_fmt="$(python3 -c "print(f'{int($dotnet_4t_ops):,}')")"
    python_1t_fmt="$(python3 -c "print(f'{int($python_1t_ops):,}')")"
    python_4t_fmt="$(python3 -c "print(f'{int($python_4t_ops):,}')")"
    java_1t_fmt="$(python3 -c "print(f'{int($java_1t_ops):,}')")"
    java_4t_fmt="$(python3 -c "print(f'{int($java_4t_ops):,}')")"

    # Determine winner: compare best of all four (4-threaded)
    local best_elixir best_dotnet best_python best_java
    best_elixir=$elixir_4t_ops
    best_dotnet=$dotnet_4t_ops
    best_python=$python_4t_ops
    best_java=$java_4t_ops
    if [ "$best_elixir" -gt "$best_dotnet" ] && [ "$best_elixir" -gt "$best_python" ] && [ "$best_elixir" -gt "$best_java" ]; then winner="Elixir (elixir_hl7) 4-threaded"; elif [ "$best_dotnet" -gt "$best_elixir" ] && [ "$best_dotnet" -gt "$best_python" ] && [ "$best_dotnet" -gt "$best_java" ]; then winner=".NET (HL7-V2) 4-threaded"; elif [ "$best_python" -gt "$best_elixir" ] && [ "$best_python" -gt "$best_dotnet" ] && [ "$best_python" -gt "$best_java" ]; then winner="Python (python-hl7) 4-threaded"; elif [ "$best_java" -gt "$best_elixir" ] && [ "$best_java" -gt "$best_dotnet" ] && [ "$best_java" -gt "$best_python" ]; then winner="Java (hl7lib) 4-threaded"; else winner="Tie"; fi

    : > "$RESULTS_FILE"
    print_report "# Competitive benchmark: HL7 Libraries"
    print_report "Generated: $(date '+%Y-%m-%d %H:%M:%S %Z')"
    print_report "Host: $(uname -sm)"
    print_report ""
    print_report "## Setup"
    print_report "- **Elixir (elixir_hl7)**: https://github.com/HCA-Healthcare/elixir-hl7 (Hex: elixir_hl7 ~> 0.12)"
    print_report "  - Wall-clock timing loop (no benchmark library) | Scenario: parse + JSON serialize"
    print_report "- **.NET (HL7-V2)**: https://github.com/Efferent-Health/HL7-V2 (HL7-V2 = $HL7_VERSION)"
    print_report "  - High-resolution Stopwatch timing (no benchmark library) | Scenario: parse + JSON serialize"
    print_report "- **Python (python-hl7)**: https://pypi.org/project/hl7/ (hl7 >= 0.4.3)"
    print_report "  - time.perf_counter() timing (no benchmark library) | Scenario: parse + JSON serialize"
    print_report "  - Discarded: hl7apy - too slow"
    print_report "- **Java (hl7lib)**: https://github.com/dellroad/hl7lib (Maven: org.dellroad:hl7lib:1.3.3)"
    print_report "  - System.nanoTime() timing (no benchmark library) | Scenario: parse + JSON serialize | Note: hl7lib uses 0-based field arrays (MSH fields shifted by one; MSH.9 returns first component only)"
    print_report "  - Discarded: HAPI - too slow"
    print_report ""
    print_report "## Results"
    print_report ""
    print_report "### Measurement Method"
    print_report "- Each library is benchmarked for 10 seconds of timed execution (after a 2-second warmup)."
    print_report "- **Throughput (ops/sec)** = total completed parse+serialize operations / elapsed wall-clock time."
    print_report "- **Total µs** = elapsed wall-clock time / operations completed, so it goes DOWN with more threads."
    print_report "- **Read / JSON µs** = each phase's per-operation cost measured by accumulating per-operation timings,"
    print_report "  then split proportionally so that Read µs + JSON µs = Total µs always holds."
    print_report "- **Total µs = Read µs + JSON µs** by construction, so the columns always add up."
    print_report ""
    print_report "| Library | Threads | Throughput (ops/sec) | Total µs | Read µs | JSON µs |"
    print_report "|---------|---------|----------------------|----------|---------|---------|"
    print_report "| Elixir (elixir_hl7) | 1 | $elixir_1t_fmt | ${elixir_1t_total_us} | ${elixir_1t_read_us} | ${elixir_1t_json_us} |"
    print_report "| Elixir (elixir_hl7) | 4 | $elixir_4t_fmt | ${elixir_4t_total_us} | ${elixir_4t_read_us} | ${elixir_4t_json_us} |"
    print_report "| .NET (HL7-V2) | 1 | $dotnet_1t_fmt | ${dotnet_1t_total_us} | ${dotnet_1t_read_us} | ${dotnet_1t_json_us} |"
    print_report "| .NET (HL7-V2) | 4 | $dotnet_4t_fmt | ${dotnet_4t_total_us} | ${dotnet_4t_read_us} | ${dotnet_4t_json_us} |"
    print_report "| Python (python-hl7) | 1 | $python_1t_fmt | ${python_1t_total_us} | ${python_1t_read_us} | ${python_1t_json_us} |"
    print_report "| Python (python-hl7) | 4 | $python_4t_fmt | ${python_4t_total_us} | ${python_4t_read_us} | ${python_4t_json_us} |"
    print_report "| Java (hl7lib) | 1 | $java_1t_fmt | ${java_1t_total_us} | ${java_1t_read_us} | ${java_1t_json_us} |"
    print_report "| Java (hl7lib) | 4 | $java_4t_fmt | ${java_4t_total_us} | ${java_4t_read_us} | ${java_4t_json_us} |"
    print_report ""
    print_report "**Throughput winner: $winner**"
    echo "Benchmark complete. Results written to $RESULTS_FILE"
}
main
