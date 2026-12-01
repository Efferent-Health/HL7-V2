#!/usr/bin/env python3
"""Simple throughput benchmark for HL7 parsing in Python.

Parses an HL7 ORM message, extracts patient fields, serializes to JSON.
Uses wall-clock timing for throughput and per-phase timing for read/json split.
Supports single-threaded and multi-threaded runs via command-line argument.
Output format: python|parse|{thread_count}|{ops}|{avg_total_us}|{avg_read_us}|{avg_json_us}

Uses python-hl7 (hl7.parse) instead of hl7apy.
"""

import json
import os
import sys
import time
from concurrent.futures import ThreadPoolExecutor, as_completed

import hl7


def find_data_file():
    """Walk up from the script directory to find data/orm-sample.hl7."""
    dir_path = os.path.dirname(os.path.abspath(__file__))
    while True:
        candidate = os.path.join(dir_path, "data", "orm-sample.hl7")
        if os.path.exists(candidate):
            return candidate
        parent = os.path.dirname(dir_path)
        if parent == dir_path:
            raise FileNotFoundError("Could not find data/orm-sample.hl7")
        dir_path = parent


SAMPLE_MESSAGE = open(find_data_file()).read().replace("\n", "\r")


FIELDS = [
    "MSH.3",
    "MSH.4",
    "MSH.5",
    "MSH.9",
    "PID.7",
    "PID.8",
    "PID.5.1",
]


def extract_field(msg, path):
    """Extract a field value from a python-hl7 message using a dotted path like 'PID.5.1'.

    python-hl7 uses 1-based HL7 field indexing directly: segment[n] is field n.
    segment[0] is the segment name.
    """
    seg_name, field_part = path.split(".", 1)
    segments = msg[seg_name]
    if not segments:
        return None
    segment = segments[0]

    field_idx_str = field_part.split(".")[0]
    try:
        field_idx = int(field_idx_str)
    except ValueError:
        return None

    if field_idx < 1 or field_idx >= len(segment):
        return None

    field = segment[field_idx]
    if field is None:
        return None

    value = str(field)
    if value is None:
        return None

    parts = field_part.split(".")
    if len(parts) > 1:
        try:
            comp_idx = int(parts[1]) - 1
            comps = value.split("^")
            if 0 <= comp_idx < len(comps):
                return comps[comp_idx]
        except (ValueError, IndexError):
            return None

    return value


def run_once(msg):
    """Run one parse + extract + serialize iteration.

    Returns (read_us, json_us, total_us) where total_us = read_us + json_us.
    """
    t0 = time.perf_counter()

    # Phase 1: Read/Parse HL7 message
    parsed = hl7.parse(msg)
    t1 = time.perf_counter()

    # Phase 2: Extract fields and serialize to JSON
    obj = {}
    for path in FIELDS:
        obj[path] = extract_field(parsed, path)
    json_string = json.dumps(obj)
    t2 = time.perf_counter()

    read_us = (t1 - t0) * 1_000_000
    json_us = (t2 - t1) * 1_000_000
    total_us = read_us + json_us
    return read_us, json_us, total_us


def run_single(msg, run_end):
    """Single-threaded timed run. Returns (iterations, wall_us, total_read_us, total_json_us, total_all_us)."""
    start = time.perf_counter()
    iterations = 0
    total_read_us = 0.0
    total_json_us = 0.0
    total_all_us = 0.0

    while time.perf_counter() < run_end:
        read_us, json_us, total_us = run_once(msg)
        total_read_us += read_us
        total_json_us += json_us
        total_all_us += total_us
        iterations += 1

    wall_us = (time.perf_counter() - start) * 1_000_000
    return iterations, wall_us, total_read_us, total_json_us, total_all_us


def worker(msg, run_end):
    """Worker for multi-threaded run. Returns (iterations, read_us, json_us, total_us)."""
    iterations = 0
    read_us = 0.0
    json_us = 0.0
    total_us = 0.0

    while time.perf_counter() < run_end:
        r, j, t = run_once(msg)
        read_us += r
        json_us += j
        total_us += t
        iterations += 1

    return iterations, read_us, json_us, total_us

def run_multi(msg, run_end, thread_count):
    """Multi-threaded timed run. Returns (total_iterations, wall_us, total_read_us, total_json_us, total_all_us)."""
    start = time.perf_counter()

    total_iterations = 0
    total_read_us = 0.0
    total_json_us = 0.0
    total_all_us = 0.0

    with ThreadPoolExecutor(max_workers=thread_count) as executor:
        futures = [executor.submit(worker, msg, run_end) for _ in range(thread_count)]
        for future in as_completed(futures):
            iters, r, j, t = future.result()
            total_iterations += iters
            total_read_us += r
            total_json_us += j
            total_all_us += t

    wall_us = (time.perf_counter() - start) * 1_000_000
    return total_iterations, wall_us, total_read_us, total_json_us, total_all_us


def print_results(thread_count, iterations, wall_us, total_read_us, total_json_us, total_all_us):
    """Print results in the same format as Elixir and .NET benchmarks."""
    ops_per_sec = int(iterations * 1_000_000 / wall_us) if wall_us > 0 else 0
    avg_total_us = f"{wall_us / iterations:.3f}" if iterations > 0 else "0.000"

    phase_sum = total_read_us + total_json_us
    if phase_sum > 0 and iterations > 0:
        share = wall_us / iterations
        avg_read_us = f"{share * (total_read_us / phase_sum):.3f}"
        avg_json_us = f"{share * (total_json_us / phase_sum):.3f}"
    else:
        avg_read_us = "0.000"
        avg_json_us = "0.000"

    print(f"python|parse|{thread_count}|{ops_per_sec}|{avg_total_us}|{avg_read_us}|{avg_json_us}")


def main():
    # Parse thread count from command-line args (default: 1)
    thread_count = 1
    if len(sys.argv) > 1:
        try:
            thread_count = int(sys.argv[1])
            if thread_count < 1:
                thread_count = 1
        except ValueError:
            thread_count = 1

    # Warmup: run for at least 2 seconds
    warmup_end = time.perf_counter() + 2.0
    while time.perf_counter() < warmup_end:
        run_once(SAMPLE_MESSAGE)

    # Timed run: run for at least 10 seconds
    run_end = time.perf_counter() + 10.0

    if thread_count <= 1:
        iterations, wall_us, total_read_us, total_json_us, _ = run_single(SAMPLE_MESSAGE, run_end)
        print_results(1, iterations, wall_us, total_read_us, total_json_us, total_read_us + total_json_us)
    else:
        iterations, wall_us, total_read_us, total_json_us, _ = run_multi(SAMPLE_MESSAGE, run_end, thread_count)
        print_results(thread_count, iterations, wall_us, total_read_us, total_json_us, total_read_us + total_json_us)


if __name__ == "__main__":
    main()

