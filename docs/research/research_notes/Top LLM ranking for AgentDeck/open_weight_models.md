# Open-weight LLMs and popular Hugging Face models (as of 11 December 2026)

Method note: about 18 tool calls. Most facts after mid-2026 come from secondary aggregators (geotoolbox, Konishi timeline, i10x, llm-stats), plus Artificial Analysis (AA), Hugging Face and Raschka/Epoch pages. Primary vendor model cards were mostly NOT fetched, so per-model benchmark figures are thin. Treat single-source specs as unverified. "Vendor" = vendor-reported; "AA" = independent Artificial Analysis run.

## Q1. Which open-weight families and sizes lead, and what is popular on Hugging Face right now?

### Takeaway
On AA's independent index, the open-weight leader in Dec 2026 is Moonshot **Kimi K3.1 Pro** (AA Index 47). It is followed by Amazon **Ergo** (38) and Tencent **Hy4** (35). Earlier in the autumn the leaders were GLM-5.3, DeepSeek V4.1-Flash and Xiaomi MiMo-V2.6-Pro. On Hugging Face, **Qwen4-35B-A3B** (released 4 Dec 2026, Apache 2.0) and its many quant and abliterated derivatives dominate trending.

### Cited Findings

**AA leaderboard snapshot (page undated, fetched 2026-12-11)**
- Open-weights top three per AA FAQ: Kimi K3.1 Pro 47 (1M ctx), Amazon Ergo 38, Tencent Hy4 35 (1M ctx). The page lists 56 open-weight models out of 137 total — [AA leaderboard](https://artificialanalysis.ai/leaderboards/models?weights=open)
- Conflicting snapshots: a Cybernews piece (~late Oct 2026) said Kimi K3.1 Pro scored 46 but its weights were not yet released, and the released-weights leaders were DeepSeek V4.1 Flash 1017 and GLM-5.3 at 32. Another AA snapshot showed MiMo-V2.6-Pro at 46 and GLM-5.3 (Max) at 45, which looks like an older index version — [AA search snapshot via WebSearch](https://artificialanalysis.ai/leaderboards/models?open_weights=open_source); [Cybernews](https://cybernews.com/ai-news/artificial-analysis-leaderboard-update-open-weight-ai-ranking-hit/) (403 on fetch; snippet only)
- Kimi K3.1 Pro weights were released Nov 4, 2026, and Amazon Ergo was released Dec 1, 2026 — [Raschka, Dec 3 2026](https://sebastianraschka.com/blog/2026/how-far-behind-are-open-weight-models.html)
- llm-stats (snapshot dated ~Dec 2026) ranks Kimi K3.1 Pro first (53.6), with DeepSeek V4.1-Flash-1017 and GLM-5.3 next — [llm-stats](https://llm-stats.com/leaderboards/open-llm-leaderboard) (search snippet)
- AA changed index versions (v4.3.2 to v5.0.1), and the same model's score drops sharply between them (e.g., GLM-5.3 44.8 to 32). Never compare scores across AA versions — [geotoolbox, updated Dec 6 2026](https://geotoolbox.ai/blog/best-open-source-llms)

**Family catalog.** Source is geotoolbox (updated Dec 6 2026) unless another source is marked. Konishi = [timeline, updated Nov 10 2026](https://hidekazu-konishi.com/entry/open_weights_llm_release_history_and_timeline.html)

| Family / model | Release | Total / active | License | Context | Modalities | Scores & notes |
|---|---|---|---|---|---|---|
| **Moonshot Kimi K3.1 Pro** | weights Nov 4 2026 ([Raschka](https://sebastianraschka.com/blog/2026/how-far-behind-are-open-weight-models.html)) | not found | not found | 1M ([AA](https://artificialanalysis.ai/leaderboards/models?weights=open)) | not found | AA 47, #1 open |
| Kimi K3 | Jul 16 2026 (weights Jul 27) | 2.8T / 104B MoE | Custom Kimi K3 License (display required above 100M MAU or $20M/mo; MaaS above $20M needs an agreement) | 1M | n/s | AA v4.3.2 43.6; BrowseComp 91.2 (vendor). Too big to self-host |
| Kimi K2.7-Code | mid-Jun 2026 | ~1T / 32B | Modified MIT | 256K | n/s | K2 API closed to new sign-ups Oct 31 2026; retirement planned end of Dec 2026. Kimi K2 earlier: SWE-bench Verified 65.8% single / 71.6% retries (vendor) |
| **Amazon Ergo** (`Amazon-FMR/Ergo`) | Dec 1 2026 | 1.1T (HF listing) | not found | not found | text-generation | AA 38. Top US open model ([HF trending](https://huggingface.co/models?pipeline_tag=text-generation&sort=trending)) |
| **Tencent Hunyuan Hy4** | Preview Aug 28 2026; final later | 770B / 49B MoE (Preview) | Preview Apache 2.0; final under a more restrictive Tencent Hy License | 1M | n/s | AA 35; vendor blind eval 2.99 |
| **Zhipu/Z.ai GLM-5.3** | Aug 14 2026 (weights ~Aug 28) | 753B / 40B MoE | Custom (Z.ai security review required for very large MaaS) | 1M | text only, no image input | AA v4.3.2 44.8, v5.0.1 32; CyberGym 84.5 (vendor). GLM-5.2: SWE-bench Pro 62.1%, HLE 40.5 (vendor card) |
| **DeepSeek V4-Pro** | preview Apr 24 2026; GA Aug 13 2026 (Konishi) | 1.6T / 49B | MIT | 1M | n/s | AA v5.0.1 23 |
| DeepSeek V4-Flash (preview) | Apr 24 2026 | 284B / 13B (Konishi) | MIT | 1M | n/s | — |
| DeepSeek V4.1-Flash / -1017 | Sep 10 2026; update Oct 17 | 552B (+196B Engram) / 8B input, 16B output active; causal encoder-decoder with native vision (Konishi) | MIT | 1M | text + vision | AA v4.3.2 45.1, v5.0.1 33. Weights ~510 GB despite the "Flash" name. Off-peak API price $0.15/$0.60 ([agentpedia snippet](https://agentpedia.codes/blog/qwen-vs-deepseek-vs-kimi-vs-glm-vs-minimax-agents-2026)) |
| DeepSeek V3.2 | Dec 1 2025 | n/s | MIT | n/s | — | Sparse Attention (Konishi). No new R-series found after R1 (Jan 2025) |
| **Qwen4-35B-A3B** | Dec 4 2026 | 35B main + ~20B lookup table + ~2B MTP drafter ≈ 56.8B published; ~3B active (8 of 256 experts + 1 shared) | Apache 2.0 | ~1M | text, image, video | Reasoning effort off to xhigh (default high). Vendor: DeepSWE 61.8, Terminal Bench 4.1 21.2, GPQA 86.9, FrontierCode-AA 16.1 (weak on hard coding vs Qwen3.8-Flash-Next 27.1). AA Index 25, #1 in AA's 40–150B class, but very verbose (175M output tokens vs 95.9M median). Ollama q4_K_M ≈ 37 GB ([i10x, Dec 4 2026](https://i10x.ai/news/qwen4-35b-a3b-open-model-benchmarks-price-hardware); [agentspulse](https://agentspulse.github.io/tutorials/qwen-4-35b-a3b-benchmarks/)) |
| Qwen3.8-27B | Aug 14 2026 | 27B dense | Apache 2.0 | n/s | n/s | GPQA 89.2, DeepSWE 42.2 (vendor, per i10x) |
| Qwen3.8-2.4T-A95B ("Max") | Aug 12 2026 | 2.4T / 95B | Qwen3.8-Max License (not Apache) | 262K native, extendable to 1.01M | n/s | Konishi |
| Qwen3.6-35B-A3B / 27B | Apr 16 / Apr 22 2026 | 35B/3B; 27B | Apache 2.0 | n/s | n/s | Focus on stability and coding (Konishi) |
| Qwen3.5 family | Feb 16 – Mar 2 2026 | 397B-A17B, 122B-A10B, 35B-A3B, 27B, 9B, 4B, 2B, 0.8B | Apache 2.0 | 262K+ | multimodal (text, image, video, docs) | Konishi; geotoolbox |
| **MiniMax M3** | Jun 2026 | 428B / 23B MoE | MiniMax Community (base grant non-commercial; commercial use needs attribution and written authorization above $20M/yr) | 1M | native image + video input | No sourced figures |
| **Xiaomi MiMo-V2.6-Pro** | Sep 21 2026 | 1.02T / 42B | MIT | 1M | text, image, video, audio | AA v4.3.2 46.3 (top open at the time), v5.0.1 30; HLE 49.4%. Tooling and quants lag |
| **StepFun Step 5 Preview** | ~Sep 20 2026 | 600B / 27B | StepFun Model License 1.0 | up to 1M | n/s | AA v4.3.2 43.7, v5.0.1 29 |
| **Meta Muse Spark Open** (not Llama) | Oct 15 2026 | 816B / 42B | Muse Model License (limited commercial use) | 1M | natively multimodal | geotoolbox; Konishi |
| Meta Muse Glimmer | Aug 10 2026 | ~30B dense | Apache 2.0 | 128K | n/s | Vendor claims it beats Gemma 4 and Qwen3.6-27B on MCP Atlas and DeepSearch QA (no figures) |
| Meta Llama 4 Scout / Maverick | Apr 2025 | 109B/17B; 400B/17B | Llama 4 Community (700M MAU clause; multimodal withheld from EU) | 10M advertised ("marketing ceiling") | multimodal | No Llama release found in 2026 (Konishi) |
| **Mistral Large 4** | preview Oct 6, GA Oct 29 2026 | 1.05T / 52B, plus 1.6B vision encoder | Mistral Ecosystem Open-Weight (modified MIT; hosted-service businesses need a commercial license) | 1M | text + vision | Konishi |
| Mistral Medium 3.5 | May 22 2026 (other trackers say Mar 18 or Apr 28) | 128B dense | Modified MIT | 256K | n/s | Merges instruct, reasoning and coding (Konishi) |
| Mistral Small 4 | Mar 16 2026 | sparse MoE, counts n/s | Apache 2.0 | 256K | multimodal | Folds the **Magistral** (reasoning), Pixtral (vision) and **Devstral** (coding) lines into one model; configurable reasoning effort (Konishi; [llm-releases](https://www.llm-releases.com/labs/mistral)) |
| Devstral Small 2 | (2025) | 24B | Apache 2.0 | n/s | — | Still open; hosted Devstral 2 retirement scheduled Jul 31 2026 ([vdf.ai](https://vdf.ai/blog/mistral-on-premises-deployment/)) |
| Mistral Large 3 / Ministral 3 | Dec 2 2025 | 675B/41B; 3B/8B/14B dense | Apache 2.0 | 256K | — | Konishi |
| **Google Gemma 4** | Apr 2 2026 (12B added Jun 2026) | E2B, E4B, 12B, up to 31B, dense + MoE | Apache 2.0 (first Gemma under Apache) | 128K (E2B/E4B), 256K (others) | audio on small sizes and 12B; 31B drops audio | geotoolbox; Konishi. Also `google/cellgemma-e4b`, a biology variant trending on HF |
| **OpenAI gpt-oss-120b / 20b** | Aug 2025; safeguard variants Oct 29 2025 | 117B/5.1B; 21B/3.6B | Apache 2.0 | 128K | text | Trails frontier open models on broad knowledge; context among the smallest (geotoolbox; Konishi). No gpt-oss successor found |
| **NVIDIA Nemotron 3.5** | Lightning Aug 11 2026; Super VL Oct 15 2026 | Lightning 30B-A3B; Super VL 120B-A12B (1M ctx, VL) | n/s | 1M (Super VL) | Super VL: vision | Sources conflict on what "Bolt" is (74B-A9B vs Gemma-4-based E4B). HF lists `NVIDIA-Nemotron-3.5-Bolt-E2B-2GB` / `-E4B-4GB` ([startrise](https://www.startrise.io/models/); [Opper](https://opper.ai/model-releases); [HF trending](https://huggingface.co/models?pipeline_tag=text-generation&sort=trending)) |
| **IBM Granite** | 4.1 Apr 29, 4.2 Aug 25, Switch 4.1 Oct 14, Docling V2 + Vision 5.0 4B Nov 30 2026 | n/s | Apache 2.0 (Switch 4.1) | n/s | Vision 5.0 4B | [startrise](https://www.startrise.io/models/) |
| **Microsoft Phi-4-reasoning-vision** | Mar 4 2026 | 15B | MIT | n/s | multimodal; selective CoT | Konishi |
| OpenBMB MiniCPM5-15B-A2.5B | ~Dec 3 2026 | 15B / 2.5B MoE | n/s | n/s | text | HF trending; GGUF ~199k downloads ([HF](https://huggingface.co/models?pipeline_tag=text-generation&sort=trending)) |
| Nanbeige4.3-3B, LiquidAI LFM2.5-24B-A2B, ERNIE-5.5-Flash-Preview, Zyphra ZAYA1.5-8B-Diffusion | late 2026 | as named | n/s | n/s | — | Seen on HF trending pages ([HF](https://huggingface.co/models?pipeline_tag=text-generation&sort=trending); [news-radar digests](https://github.com/datnguyenquy94/news-radar/issues/1343)) |

**HF trending, text-generation (fetched 2026-12-11)** — [HF](https://huggingface.co/models?pipeline_tag=text-generation&sort=trending)
- Top 30 includes, with approximate downloads: Nanbeige4.3-3B; Amazon-FMR/Ergo (1.1T, 43.1k downloads, 3.01k likes); `strata-engine/Qwen4-35B-A3B-Strata` (1.46M); `prism-ml/Ternary-Bonsai-2.5-27B-GGUF` (1.41M); `ISTA-DASLab/Inkling-2-Mini-GSQ-RCO-GGUF` (409k); many Qwen4-35B-A3B abliterated or "uncensored" GGUFs (orcarouter 349k, OS-Software Heretic-v2 489k, alesha-pro 197k, SC117 254k); `meta-llama/Llama-3.1-8B-Instruct` (3.54M, still a top download).
- Per GitHub digests: Qwen3.8-27B led likes in early Dec (~22k likes, ~4.95M downloads, Dec 1), and Qwen4-35B-A3B took over by Dec 10 — [news-radar Dec 1](https://github.com/datnguyenquy94/news-radar/issues/1256); [Dec 10](https://github.com/datnguyenquy94/news-radar/issues/1343)

### Inferences
- The flagship open tier (Kimi K3.x, GLM-5.3, DeepSeek V4.x, MiMo, Mistral Large 4, Muse Spark) is all 0.5–2.8T MoE. None of it runs locally on consumer hardware, so for local use it matters only through APIs or OpenRouter-style providers.
- Licenses are drifting away from Apache/MIT at the top end (Kimi, MiniMax, Step, Muse, Qwen3.8-Max, Tencent Hy, Mistral Ecosystem). Apache/MIT now holds mainly for DeepSeek, MiMo, Qwen non-Max, Gemma 4, gpt-oss and Mistral Small 4.
- Hugging Face trending is dominated by community quants and abliterations of one new Qwen release. Trending reflects novelty, not quality.

### Gaps
- Primary model cards were not fetched for Kimi K3.1 Pro, Ergo, GLM-5.3, DeepSeek V4.x or MiniMax M3. Parameters, licenses and modalities for Kimi K3.1 Pro and Ergo were not found.
- No sourced SWE-bench Verified, LiveCodeBench, AIME, BFCL, tau-bench or MMMU numbers for most 2026 models. Only scattered vendor figures above.
- Nothing found on Ai2 OLMo or Cohere Command open weights in 2026, on Qwen-Coder or Qwen-VL 2026 releases, or on DeepSeek R-series after R1.
- The HF "most downloaded" (all-time or monthly) sort was not fetched; only trending.
- GGUF quantizers (unsloth, bartowski, lmstudio-community): no source covering their current popularity was fetched. Only one example: an unsloth Qwen3.5-27B Q3_K_M GGUF failed in older Ollama with "unknown architecture 'qwen35'" ([hirokuze](https://github.com/hirokuze/local-llm-benchmark-rx9070xt)).

## Q2. Best per category, and known weaknesses

### Takeaway
Sources pick Kimi K3.1 Pro for overall and agentic quality, and DeepSeek V4.1-Flash for cost. GLM-5.x leads long-horizon agentic coding. MiniMax M3, MiMo-V2.6-Pro, Mistral Large 4 and Qwen4 are the multimodal picks. Per-category evidence is thin and mostly secondary.

### Cited Findings
- Coding agents: one comparison names Kimi K3.1 Pro as the top pick on its independent index and DeepSeek V4.1 Flash as the cost pick ($0.15/$0.60 off-peak) — [agentpedia](https://agentpedia.codes/blog/qwen-vs-deepseek-vs-kimi-vs-glm-vs-minimax-agents-2026) (search snippet; fetch failed with an SSL error)
- DeepSeek V4-Pro leads on open coding numbers; GLM-5.2 is strong on long-horizon agentic work; MiniMax M3 leans toward reasoning and multimodal; Qwen and Kimi are all-rounders — [Irenic Tech](https://irenictech.com/blog/best-open-source-llms-2026) (snippet)
- Agentic browsing: Kimi K3 BrowseComp 91.2 (vendor) — [geotoolbox](https://geotoolbox.ai/blog/best-open-source-llms)
- Math/science: Qwen3.8-27B GPQA 89.2; Qwen4-35B-A3B GPQA 86.9 (vendor) — [i10x](https://i10x.ai/news/qwen4-35b-a3b-open-model-benchmarks-price-hardware)
- Small-model agentic coding: Qwen4-35B-A3B DeepSWE 61.8 vs 42.2 for Qwen3.8-27B (vendor). It is weak on hard coding (FrontierCode-AA 16.1). Alibaba warns that low reasoning effort can cost more in agent loops through retries — [i10x](https://i10x.ai/news/qwen4-35b-a3b-open-model-benchmarks-price-hardware)
- Vision/multimodal: MiMo-V2.6-Pro (text, image, video, audio), MiniMax M3 (native image + video), Mistral Large 4 (vision encoder), Nemotron 3.5 Super VL (120B-A12B), Phi-4-reasoning-vision 15B, Gemma 4. GLM-5.3 has no image input — [geotoolbox](https://geotoolbox.ai/blog/best-open-source-llms); [Konishi](https://hidekazu-konishi.com/entry/open_weights_llm_release_history_and_timeline.html); [startrise](https://www.startrise.io/models/)
- Known weaknesses found:
  - Qwen4-35B-A3B is extremely verbose (AA: 175M output tokens vs 95.9M median) — [agentspulse/AA via search](https://agentspulse.github.io/tutorials/qwen-4-35b-a3b-benchmarks/)
  - Qwen3.5-9B gave empty responses at times and scored 3/10 on MMLU in one suite — [hirokuze](https://github.com/hirokuze/local-llm-benchmark-rx9070xt)
  - Newer Qwen GGUF arch tags are rejected by older Ollama builds — [localaimaster](https://localaimaster.com/blog/rx-9070-xt-local-ai)
  - gpt-oss-120b is weak on broad knowledge and has only 128K context — [geotoolbox](https://geotoolbox.ai/blog/best-open-source-llms)
  - MiMo has poor tooling and quant support — [geotoolbox](https://geotoolbox.ai/blog/best-open-source-llms)
  - Llama 4's 10M context is a marketing ceiling — [geotoolbox](https://geotoolbox.ai/blog/best-open-source-llms)
- Benchmarks also cited: Kimi K2 SWE-bench Verified 65.8% / 71.6% (vendor); GLM-5.2 SWE-bench Pro 62.1% (vendor) — [geotoolbox](https://geotoolbox.ai/blog/best-open-source-llms)

### Inferences
- The many "abliterated" or "uncensored" Qwen4 derivatives on HF trending suggest users find refusals or political filtering restrictive in the base Qwen release. This is not directly sourced.
- For creative writing, no sourced ranking was found. `Gryphe/Qwen4-35B-A3B-StyleTune` exists on HF, but that is not evidence of quality.

### Gaps
- No BFCL or tau-bench leaderboard data was fetched. Function-calling quality is unranked here.
- No sourced reports were found on tool-call format bugs, looping or chat-template issues for 2026 models specifically, beyond the Ollama arch-tag issue.
- No sourced information on censorship or political filters for Chinese models in 2026.
- No LMArena (text or WebDev) or creative-writing ranking was retrieved.

## Q3. What runs on the user's PC (RX 9070 XT 16 GB, 32 GB RAM, Ollama on Windows), and how do open models compare to the closed frontier?

### Takeaway
Ollama on Windows does not list the RX 9070 XT (gfx1201) for ROCm. Expect the Vulkan backend there; ROCm is the supported path on Linux. Measured sweet spots: **gpt-oss:20b (~92 tok/s)**, Qwen3 14B (~52), Qwen3.5 9B (58–92), Gemma 4 12B Q4_K_M (55–65). Dense 27B at Q4 spills over 16 GB and collapses to ~6 tok/s. Small MoEs that spill, such as Qwen3-Coder-30B-A3B, still manage ~23–31 tok/s. The open frontier trails closed models by about 3–4 months (Epoch ECI / AA Progress) and by ~18 AA Intelligence points (47 vs 65).

### Cited Findings
**Hardware/backends**
- Ollama's GPU docs list the RX 9070 XT (gfx1201) on Linux with ROCm v7. The Windows support table "stops at RDNA 3" (as of Aug 9 2026), so Windows needs Vulkan — [localaimaster](https://localaimaster.com/blog/rx-9070-xt-local-ai)
- Measured in Ollama v0.18.2 with ROCm on Ubuntu 24.04, on a Ryzen 7 9800X3D + RX 9070 XT (same CPU as the user). Settings: 150 output tokens, thinking off, 3-run average:
  - gpt-oss:20b 91.9 tok/s (33/34 accuracy)
  - qwen3:14b 52.2 (33/34)
  - qwen3.5:9b 57.8 (25/34)
  - qwen3.5:27b Q4_K_M (17 GB) 6.3 tok/s due to VRAM overflow
  - The author advises staying under about 20B at Q4.
  - [hirokuze repo](https://github.com/hirokuze/local-llm-benchmark-rx9070xt); [localaimaster](https://localaimaster.com/blog/rx-9070-xt-local-ai)
- llama.cpp b10068 on Windows, ROCm vs Vulkan (generation / prompt processing, t/s):
  - Qwen3.5 9B Q4_K_M: gen 81.7 vs 92.3; PP 3,609 vs 2,490
  - Gemma 4 12B Q4_K_M: gen 54.5 vs 64.6
  - Qwen3-Coder-30B-A3B Q4_K_M (~18 GB, spills): gen 30.6 vs 22.6; PP 274 vs 529
  - [localaimaster](https://localaimaster.com/blog/rx-9070-xt-local-ai)
- Vulkan (RADV) beat ROCm by about 20% on 8B and 9% on 14B in llama.cpp. Other reports show 137 vs 111 tok/s — [vachsark](https://blog.vachsark.com/blog/vulkan-beats-rocm/); [hearthscale](https://hearthscale.com/blog/local-ai-amd-gpu) (snippets)
- Qwen4-35B-A3B: Ollama q4_K_M is ~37 GB, FP8 ~60 GB, BF16 ~114 GB. i10x says 24 and 32 GB cards need offload; its targets are 48 GB+ cards or 64 GB Macs — [i10x](https://i10x.ai/news/qwen4-35b-a3b-open-model-benchmarks-price-hardware)
- HF has smaller community quants of Qwen4-35B-A3B (e.g., "LookAtMyQuant-3.5-10.6GB", "-14.7GB") and ternary/low-bit GGUFs (Ternary-Bonsai-2.5-27B, GSQ-RCO quants) — [HF trending](https://huggingface.co/models?pipeline_tag=text-generation&sort=trending)

**Open vs closed gap**
- AA Intelligence Index (current page): Claude Fable 5.2 (Max) 65; GPT-6.2 Astra (Max) 62; Gemini 4 Neon (Xhigh) 62; Claude Opus 5.5 (Max) 59. Best open model is Kimi K3.1 Pro at 47, a gap of ~18 points — [AA](https://artificialanalysis.ai/leaderboards/models?weights=open)
- Raschka (Dec 3 2026, AA Progress Index):
  - Kimi K3.1 Pro (337) is ~93 days behind Claude Fable 5.1; the gap was 64 days at its Nov 4 release.
  - Amazon Ergo (323) is ~177 days behind.
  - Frontier Claude Fable 5.2 scores 368.
  - Flagship open releases launch about 2–6 months behind.
  - [Raschka](https://sebastianraschka.com/blog/2026/how-far-behind-are-open-weight-models.html)
- Epoch (May 2026): since Jan 2026 the best open models have lagged closed models by an average of 4 months (~8 ECI points). The earlier average (Jan 2023 – Oct 2025) was 3 months, and the June 2026 brief says the gap is widening slightly. On cyber tasks, the lag is 6–7 months (Epoch, Oct 2026) or 4–7 months (UK AISI) — [Epoch ECI gap](https://epoch.ai/data-insights/open-closed-eci-gap); [Epoch Brief Jun 2026](https://epochai.substack.com/p/the-epoch-brief-june-1-2026); [AISI](https://aisi.gov.uk/blog/how-far-behind-the-frontier-are-leading-open-weight-models-on-cyber) (search snippets)
- Other estimates:
  - 8–10 months on private benchmarks and 4–6 months on public ones — [LessWrong](https://www.lesswrong.com/posts/rJcCrXyEsJKmmDpWG/how-far-behind-are-open-models) (snippet)
  - Arena: frontier vs open gap widened to 29 Elo — [cryptobriefing](https://cryptobriefing.com/arena-ai-frontier-open-weight-model-gap-widens/) (snippet, undated)

### Inferences
- On 16 GB VRAM + 32 GB RAM, the realistic Ollama picks are gpt-oss:20b (fast, Apache, good tool use per its suite score), Qwen3/3.5 9–14B, Gemma 4 12B, Nemotron 3.5 Bolt E2B/E4B, and Qwen3-Coder-30B-A3B or similar ~3B-active MoEs with partial offload.
- Qwen4-35B-A3B at q4_K_M (~37 GB) exceeds 16 GB VRAM plus a comfortable share of 32 GB RAM. Only a ~10.6–14.7 GB community quant would be practical, and quality at those sizes is unverified.
- On Windows, benchmark both Vulkan and ROCm builds if possible. Vulkan wins generation for models that fit in VRAM; ROCm won generation for the spilled MoE.
- All measured figures are short-output, thinking-off runs. Long contexts and reasoning mode will lower effective throughput.

### Gaps
- No Windows-specific Ollama (Vulkan) tok/s measurements for this card were found. The Ollama numbers are from Linux/ROCm, and the Windows numbers are from llama.cpp.
- No measured tok/s for Qwen4-35B-A3B, Qwen3.8-27B, Nemotron 3.5 Bolt or MiniCPM5 on RDNA4.
- The current Ollama library listings (which 2026 models have official tags) were not fetched.
- The primary Epoch page was not fetched. Epoch numbers come from search snippets.
