#!/usr/bin/env python3
"""Verify the registered Agent Audio MCP; --generate adds one 3-second smoke WAV.

Run with Agent Audio's app venv Python. Outputs stay outside Unity Assets.
"""

from __future__ import annotations

import argparse
import array
import asyncio
import datetime
import hashlib
import json
import math
import os
import sys
import time
import tomllib
import uuid
import wave
from pathlib import Path

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

PROMPT = "A clean cinematic metallic impact, isolated one-shot, no music, no voice."


def save(path: Path, value: dict) -> None:
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + "\n")


def wav_metrics(path: Path) -> dict:
    with wave.open(str(path), "rb") as audio:
        rate = audio.getframerate()
        frames = audio.getnframes()
        channels = audio.getnchannels()
        width = audio.getsampwidth()
        raw = audio.readframes(frames)
    assert width == 2, f"Expected PCM16 smoke output, got sample width {width}"
    assert len(raw) == frames * channels * width, "Truncated WAV"
    samples = array.array("h", raw)
    if sys.byteorder != "little":
        samples.byteswap()
    peak = max(abs(value) for value in samples) / 32768
    rms = math.sqrt(sum((value / 32768) ** 2 for value in samples) / len(samples))
    assert abs(frames / rate - 3.0) <= 1 / rate, "Unexpected duration"
    assert rms > 1e-5, "Silent or nearly silent output"
    return {
        "path": str(path),
        "bytes": path.stat().st_size,
        "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
        "duration_seconds": frames / rate,
        "sample_rate": rate,
        "channels": channels,
        "sample_width_bytes": width,
        "frames": frames,
        "peak_linear": peak,
        "peak_dbfs": 20 * math.log10(peak) if peak else None,
        "rms_dbfs": 20 * math.log10(rms) if rms else None,
        "full_scale_samples": sum(value in (-32768, 32767) for value in samples),
        "non_finite_samples": 0,
        "non_finite_note": "PCM16 integer samples are finite by format.",
        "listening_quality": "not_assessed",
    }


async def main(generate: bool) -> None:
    config_root = Path(os.environ.get("CODEX_HOME", str(Path.home() / ".codex")))
    entry = tomllib.loads((config_root / "config.toml").read_text())["mcp_servers"]["agent-audio"]
    root = Path(entry["env"]["AGENT_AUDIO_HOME"])
    stamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    run = root / "tests" / f"mcp-smoke-{stamp}-{uuid.uuid4().hex[:8]}"
    run.mkdir(parents=True, exist_ok=False)
    result_path = run / "result.json"
    report = {"started_utc": stamp, "generate_requested": generate, "success": False}
    save(result_path, report)
    print(f"RESULT={result_path}", flush=True)
    env = os.environ.copy()
    env.update(entry.get("env", {}))
    server = StdioServerParameters(command=entry["command"], args=entry["args"], env=env)
    try:
        with (run / "mcp-stderr.log").open("x") as error_log:
            async with stdio_client(server, errlog=error_log) as (read, write):
                async with ClientSession(
                    read, write, read_timeout_seconds=datetime.timedelta(seconds=600)
                ) as session:
                    initialized = await session.initialize()
                    report["server_info"] = initialized.serverInfo.model_dump(mode="json")
                    listing = await session.list_tools()
                    report["tools"] = [tool.model_dump(mode="json") for tool in listing.tools]
                    assert {tool.name for tool in listing.tools} == {"audio_status", "generate_audio"}
                    status = await session.call_tool("audio_status", {})
                    report["audio_status"] = status.model_dump(mode="json")
                    assert not status.isError, "audio_status returned an MCP error"
                    assert status.structuredContent["runtime_ready"], "Runtime not ready"
                    save(result_path, report)
                    print("MCP_STATUS_READY=true", flush=True)
                    if generate:
                        output = root / "output" / f"installation-smoke-{stamp}-{uuid.uuid4().hex[:8]}.wav"
                        assert not output.exists(), "Refusing to reuse an output path"
                        arguments = {"prompt": PROMPT, "seconds": 3.0, "output_path": str(output)}
                        report["generation_arguments"] = arguments
                        started = time.perf_counter()
                        response = await session.call_tool("generate_audio", arguments)
                        report["generation_elapsed_seconds"] = time.perf_counter() - started
                        report["generation_response"] = response.model_dump(mode="json")
                        assert not response.isError, "generate_audio returned an MCP error"
                        assert any(
                            getattr(item, "text", None) == str(output) for item in response.content
                        ), "Unexpected generated path"
                        report["wav"] = wav_metrics(output)
                        print(f"WAV={output}", flush=True)
                    report["success"] = True
    except BaseException as error:
        report["error"] = repr(error)
        raise
    finally:
        report["finished_utc"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
        save(result_path, report)
    print(json.dumps({"success": True, "result_path": str(result_path), "generation_elapsed_seconds": report.get("generation_elapsed_seconds")}), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--generate", action="store_true", help="Generate one 3-second installation test WAV")
    args = parser.parse_args()
    asyncio.run(main(args.generate))
