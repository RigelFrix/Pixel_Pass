# Vefects Impact Frame Port (URP A/B sample)

Ground-up URP port for A/B vs Screen Impact (key **G**).

## What it does

- **Polar** Vefects noise warp (same contract as Screen Impact)
- Boost → Contrast → Invert → Desaturate; solid BW only during **Invert**
- **No LUT Core** radial wave

## PixelPass during flash

While Port **or** Screen Impact is active, `OutlinedPixelate` **does not enqueue**.
The flash runs on the unpixelated frame. Camera snap / grid math are unchanged.

| Pass | Event |
|------|--------|
| PixelPass | skipped while impact active |
| Port / Screen Impact | `AfterRenderingPostProcessing + 1` |

## Setup

1. **Tools → Screen Impact → Vefects Port → Apply Setup**
2. Play: **G** = Port, **F** = Screen Impact (default)

## Diagnostics

Dev Log + **H** / auto fire dumps → `Logs/dev-session.log`
