msg = File.read!(Path.join([__DIR__, "..", "data", "orm-sample.hl7"]))

# Parse thread count from command-line args (default: 1)
# mix run passes "--" as the first arg when using "mix run script.exs -- N"
args = System.argv() |> Enum.drop_while(&(&1 == "--"))

thread_count =
  if length(args) > 0 do
    case Integer.parse(hd(args)) do
      {n, ""} when n > 0 -> n
      _ -> 1
    end
  else
    1
  end

defmodule Bench do
  def run_once(msg) do
    # Phase 1: Read/Parse HL7 message
    t0 = :os.system_time(:microsecond)
    m = HL7.Message.new(msg)
    t1 = :os.system_time(:microsecond)

    # Phase 2: Build JSON and serialize to string
    json_obj = %{
      "MSH.3" => hd_field(m, "MSH.3"),
      "MSH.4" => hd_field(m, "MSH.4"),
      "MSH.5" => hd_field(m, "MSH.5"),
      "MSH.9" => hd_field(m, "MSH.9"),
      "PID.7" => hd_field(m, "PID.7"),
      "PID.8" => hd_field(m, "PID.8"),
      "PID.5.1" => hd_field(m, "PID.5.1")
    }
    json_string = Jason.encode!(json_obj)
    t2 = :os.system_time(:microsecond)

    # total = read + json by construction
    %{read_us: t1 - t0, json_us: t2 - t1, total_us: (t2 - t1) + (t1 - t0), json: json_string}
  end

  defp hd_field(m, path) do
    [seg_name, field_part] = String.split(path, ".", parts: 2)

    seg = Enum.find(m.segments, fn s -> hd(s) == seg_name end)

    case seg do
      nil -> nil
      s ->
        # Segments are flat lists: [name, "|", encoding, field1, field2, ...]
        # Strip any component subscript (e.g. "5.1" -> "5")
        field_idx_str = field_part |> String.split(".") |> List.first()
        field_idx = String.to_integer(field_idx_str)
        s |> Enum.at(field_idx + 2, nil)
    end
  end

  def warmup(msg, end_time) do
    if :os.system_time(:microsecond) < end_time do
      run_once(msg)
      warmup(msg, end_time)
    end
  end

  # Single-threaded timed run: runs until end_time.
  # Returns {iterations, wall_clock_us, total_read_us, total_json_us, total_all_us}.
  def timed_run_single(msg, end_time) do
    start_time = :os.system_time(:microsecond)
    {iterations, read_us, json_us, total_us} =
      timed_run_single_until(msg, end_time, 0, 0, 0, 0)
    end_wall = :os.system_time(:microsecond)
    {iterations, end_wall - start_time, read_us, json_us, total_us}
  end

  defp timed_run_single_until(msg, end_time, iterations, read_us, json_us, total_us) do
    if :os.system_time(:microsecond) < end_time do
      result = run_once(msg)
      timed_run_single_until(
        msg,
        end_time,
        iterations + 1,
        read_us + result.read_us,
        json_us + result.json_us,
        total_us + result.total_us
      )
    else
      {iterations, read_us, json_us, total_us}
    end
  end

  # Multi-threaded timed run: each thread runs until end_time.
  # Returns {total_iterations, wall_clock_us, total_read_us, total_json_us, total_all_us}.
  # wall_clock_us is the elapsed wall-clock time of the whole parallel run.
  # Each total is the accumulated per-operation microseconds across all threads
  # and all iterations; dividing a total by total_iterations yields the average
  # per-operation microseconds for that phase, and total_us = read_us + json_us.
  def timed_run_multi(msg, end_time, thread_count) do
    start_time = :os.system_time(:microsecond)

    results =
      1..thread_count
      |> Task.async_stream(fn _ ->
        {iterations, read_us, json_us, total_us} =
          timed_run_multi_until(msg, end_time, 0, 0, 0, 0)

        %{iterations: iterations, read_us: read_us, json_us: json_us, total_us: total_us}
      end, max_concurrency: thread_count, timeout: 300_000)
      |> Enum.to_list()
      |> Enum.map(fn {:ok, r} -> r end)

    total_iterations = results |> Enum.map(&(&1.iterations)) |> Enum.sum()
    total_read = results |> Enum.map(&(&1.read_us)) |> Enum.sum()
    total_json = results |> Enum.map(&(&1.json_us)) |> Enum.sum()
    total_all = results |> Enum.map(&(&1.total_us)) |> Enum.sum()
    end_wall = :os.system_time(:microsecond)
    wall_clock_us = end_wall - start_time

    {total_iterations, wall_clock_us, total_read, total_json, total_all}
  end

  defp timed_run_multi_until(msg, end_time, iterations, read_us, json_us, total_us) do
    if :os.system_time(:microsecond) < end_time do
      result = run_once(msg)
      timed_run_multi_until(
        msg,
        end_time,
        iterations + 1,
        read_us + result.read_us,
        json_us + result.json_us,
        total_us + result.total_us
      )
    else
      {iterations, read_us, json_us, total_us}
    end
  end
end

# Warmup: run for at least 2 seconds
warmup_until = :os.system_time(:microsecond) + 2_000_000
Bench.warmup(msg, warmup_until)

# Timed run: run for at least 10 seconds
run_until = :os.system_time(:microsecond) + 10_000_000

{iterations, wall_clock_us, total_read_us, total_json_us, _total_all_us} =
  if thread_count <= 1 do
    Bench.timed_run_single(msg, run_until)
  else
    Bench.timed_run_multi(msg, run_until, thread_count)
  end

# Throughput and total µs use the actual measured wall-clock elapsed time, so the
# number goes DOWN with more threads (more operations completed in parallel).
ops_per_sec = if wall_clock_us > 0, do: round(iterations * 1_000_000 / wall_clock_us), else: 0
avg_total_us = if iterations > 0, do: :erlang.float_to_binary(wall_clock_us / iterations, decimals: 3), else: "0.000"

# Split the total into read/json shares based on the measured per-phase ratio so
# that read + json = total always holds. These reflect the real relative cost of
# parsing vs serializing.
phase_sum = total_read_us + total_json_us
avg_read_us =
  if phase_sum > 0 and iterations > 0 do
    :erlang.float_to_binary((wall_clock_us / iterations) * (total_read_us / phase_sum), decimals: 3)
  else
    "0.000"
  end
avg_json_us =
  if phase_sum > 0 and iterations > 0 do
    :erlang.float_to_binary((wall_clock_us / iterations) * (total_json_us / phase_sum), decimals: 3)
  else
    "0.000"
  end

IO.puts("elixir|parse|#{thread_count}|#{ops_per_sec}|#{avg_total_us}|#{avg_read_us}|#{avg_json_us}")
