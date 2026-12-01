defmodule ElixirBenchmark.MixProject do
  use Mix.Project

  def project do
    [
      app: :elixir_benchmark,
      version: "0.1.0",
      description: "HL7 throughput benchmark using the public elixir_hl7 Hex package",
      elixir: "~> 1.18",
      start_permanent: Mix.env() == :prod,
      deps: deps()
    ]
  end

  defp deps do
    [
      {:elixir_hl7, "~> 0.12"},
      {:jason, "~> 1.4"}
    ]
  end
end
