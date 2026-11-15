#!/usr/bin/env python3
"""
Обработка звуков для игры (без numpy — звуки короткие, хватает чистого Python + ffmpeg для декодирования).

  slice  ВХОД ПРЕФИКС [--max N] [--max-len С] [--thresh ДБ]
         нарезать серию ударов на отдельные звуки (каждый удар — свой файл ПРЕФИКС_1.wav, _2.wav …)
  trim   ВХОД ВЫХОД [--start С] [--end С] [--max-len С] [--fade С]
         обрезать тишину в начале и конце (или взять кусок start..end), плавно погасить хвост
  level  ФАЙЛ.wav … [--target ДБ]
         выровнять громкость: самые громкие 50 мс каждого звука — на одном уровне (target, по умолчанию −16 дБ),
         пик не выше −1 дБ. Так короткий щелчок и длинная мелодия звучат примерно одинаково громко.
  stats  ФАЙЛ … — длительность, пик и громкость самого громкого места

Все выходные файлы — WAV 44.1 кГц, 16 бит, моно (для звуков в 3D-мире нужен моно).
"""
import array
import math
import os
import subprocess
import sys
import wave

RATE = 44100


def decode(path):
    """Файл любого формата → список отсчётов float (-1..1), моно 44.1 кГц."""
    raw = subprocess.run(
        ["ffmpeg", "-v", "error", "-i", path, "-ac", "1", "-ar", str(RATE), "-f", "s16le", "-"],
        check=True, capture_output=True).stdout
    a = array.array("h")
    a.frombytes(raw)
    return [s / 32768.0 for s in a]


def write(path, samples):
    a = array.array("h", (max(-32767, min(32767, int(round(s * 32767)))) for s in samples))
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(a.tobytes())


def db(x):
    return 20 * math.log10(max(x, 1e-9))


def envelope(samples, win=0.005):
    """Огибающая: максимум модуля в окнах по win секунд."""
    n = max(1, int(RATE * win))
    return [max(abs(s) for s in samples[i:i + n]) for i in range(0, len(samples), n)], n


def loudest_rms(samples, win=0.05):
    """RMS самого громкого окна (≈ насколько громко звучит звук на слух в самый громкий момент)."""
    n = int(RATE * win)
    if len(samples) <= n:
        return math.sqrt(sum(s * s for s in samples) / max(1, len(samples)))
    best = 0.0
    step = n // 4
    for i in range(0, len(samples) - n, step):
        chunk = samples[i:i + n]
        best = max(best, sum(s * s for s in chunk) / n)
    return math.sqrt(best)


def fade(samples, fade_in=0.002, fade_out=0.02):
    out = list(samples)
    fi = min(len(out), int(RATE * fade_in))
    fo = min(len(out), int(RATE * fade_out))
    for i in range(fi):
        out[i] *= i / fi
    for i in range(fo):
        out[-1 - i] *= i / fo
    return out


def trim_silence(samples, thresh_db=-50, pre=0.004, tail_db=-46):
    env, n = envelope(samples)
    peak = max(env) if env else 0
    if peak <= 0:
        return samples
    start_t = 10 ** (thresh_db / 20)
    start = next((i for i, v in enumerate(env) if v > start_t), 0)
    end_t = 10 ** (tail_db / 20)
    end = len(env) - next((i for i, v in enumerate(reversed(env)) if v > end_t), 0)
    a = max(0, start * n - int(RATE * pre))
    b = min(len(samples), end * n + n)
    return samples[a:b]


def cmd_slice(args):
    src, prefix = args[0], args[1]
    opts = parse_opts(args[2:])
    max_n = int(opts.get("max", 8))
    max_len = float(opts.get("max-len", 0.6))
    thresh = float(opts.get("thresh", -30))
    s = decode(src)
    env, n = envelope(s)
    peak = max(env)
    on_t = peak * 10 ** (thresh / 20)          # начало удара — выше порога относительно самого громкого
    off_t = peak * 10 ** ((thresh - 14) / 20)   # конец — когда стихло
    hits, i = [], 0
    while i < len(env):
        if env[i] > on_t:
            j = i
            quiet = 0
            while j < len(env) and (j - i) * n < max_len * RATE:
                quiet = quiet + 1 if env[j] < off_t else 0
                if quiet * n > 0.03 * RATE:   # 30 мс тишины — удар закончился
                    break
                j += 1
            a = max(0, i * n - int(RATE * 0.004))
            b = min(len(s), j * n)
            hits.append(s[a:b])
            i = j + 1
        else:
            i += 1
    hits = hits[:max_n]
    for k, h in enumerate(hits, 1):
        out = f"{prefix}_{k}.wav"
        write(out, fade(h, 0.001, min(0.03, len(h) / RATE / 3)))
        print(f"{out}: {len(h) / RATE:.3f} с, пик {db(max(abs(x) for x in h)):.1f} дБ")


def cmd_trim(args):
    src, dst = args[0], args[1]
    opts = parse_opts(args[2:])
    s = decode(src)
    if "start" in opts or "end" in opts:
        a = int(float(opts.get("start", 0)) * RATE)
        b = int(float(opts.get("end", len(s) / RATE)) * RATE)
        s = s[a:b]
    s = trim_silence(s, tail_db=float(opts.get("tail", -46)))
    if "max-len" in opts:
        s = s[:int(float(opts["max-len"]) * RATE)]
    s = fade(s, 0.002, float(opts.get("fade", 0.03)))
    write(dst, s)
    print(f"{dst}: {len(s) / RATE:.3f} с")


def cmd_level(args):
    opts = parse_opts(args)
    target = float(opts.get("target", -16))
    files = [a for i, a in enumerate(args) if not a.startswith("--") and not (i > 0 and args[i - 1].startswith("--"))]
    for f in files:
        s = decode(f)
        rms = loudest_rms(s)
        gain = 10 ** ((target - db(rms)) / 20)
        peak = max(abs(x) for x in s) * gain
        limit = 10 ** (-1 / 20)
        if peak > limit:
            gain *= limit / peak            # не даём пику выше −1 дБ (иначе щелчки клиппуют)
        s = [x * gain for x in s]
        write(f, s)
        print(f"{os.path.basename(f)}: громкое место {db(loudest_rms(s)):.1f} дБ, пик {db(max(abs(x) for x in s)):.1f} дБ")


def cmd_stats(args):
    for f in args:
        s = decode(f)
        print(f"{os.path.basename(f):28s} {len(s) / RATE:5.2f} с  пик {db(max(abs(x) for x in s)):6.1f} дБ  громкое место {db(loudest_rms(s)):6.1f} дБ")


def parse_opts(args):
    opts, i = {}, 0
    while i < len(args):
        if args[i].startswith("--"):
            key = args[i][2:]
            val = args[i + 1] if i + 1 < len(args) and not args[i + 1].startswith("--") else "1"
            opts[key] = val
            i += 2 if val != "1" or (i + 1 < len(args) and args[i + 1] == "1") else 1
        else:
            i += 1
    return opts


if __name__ == "__main__":
    {"slice": cmd_slice, "trim": cmd_trim, "level": cmd_level, "stats": cmd_stats}[sys.argv[1]](sys.argv[2:])
