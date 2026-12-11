# Abliterated and uncensored open-weight LLMs (state as of 2026-12-11)

Scope note: descriptive research only. Figures dated where the source dates them. Many 2026 "best uncensored model" pages are SEO/affiliate blogs with internal contradictions; they are flagged where used. Primary sources prioritised: arXiv papers, Hugging Face model cards, Ollama library, independent HF eval reports (DreamFast "abliterlitics").

## Which abliterated/uncensored models are most used and best regarded, by size class? Who makes them, and with what techniques?

### Takeaway
huihui-ai (huihui_ai on Ollama) is by far the highest-volume publisher and its Gemma 4, Qwen 3.5/3.6/3.8 and DeepSeek-R1 abliterations dominate Ollama pulls; Heretic (p-e-w, automated optimizer, now ARA by default) is the technique the community regards as best at preserving capability, and independent evals show many low-KL variants (huihui included on Qwen3.8-27B) sit within ~1pp of base on MMLU-Pro/IFEval. Full fine-tunes (Nous Hermes 4, Dolphin) are a separate "uncensored by training" lineage rather than abliteration.

### Cited Findings

**Makers and lineages**
- huihui-ai: Ollama namespace `huihui_ai` lists 102 models; top by pulls (snapshot 2026-12-11, relative dates as shown): gemma-4-abliterated 1.5M (updated ~6 months ago; tags vision/tools/thinking/audio), qwen3.5-abliterated 824.2K, deepseek-r1-abliterated 784K (thinking only), Qwen3.8-abliterated 535.8K (3 months ago; vision/tools/thinking), qwen3-abliterated 509.3K, gpt-oss-abliterated 458.9K, Qwen3.6-abliterated 434.4K (7 months ago; vision/tools/thinking), glm-4.7-flash-abliterated 341.5K (10 months ago; tools/thinking), qwen2.5-coder-abliterate 249K, llama3.3-abliterated 64.7K; a Qwen4-abliterated entry appeared "9 hours ago" (3.8K pulls) — [Ollama: huihui_ai](https://ollama.com/huihui_ai)
- huihui-ai method is manual layer-band abliteration; card calls it "a crude, proof-of-concept implementation to remove refusals ... without using TransformerLens" (uses remove-refusals-with-transformers). Qwen3.8-27B card: latest update ablates layers 18–51, MTP and vision untouched, Apache-2.0, 200,986 downloads last month, Ollama tag `huihui_ai/Qwen3.8-abliterated` — [HF: huihui-ai/Huihui-Qwen3.8-27B-abliterated](https://huggingface.co/huihui-ai/Huihui-Qwen3.8-27B-abliterated)
- Third-party wiki reports huihui-ai had 159 public repos at its writing date and that its workflow predates Heretic and stays manual (source returned 403 to direct fetch; seen via search snippet only) — [abliteration.org wiki](https://abliteration.org/wiki/huihui-ai-models-explained/)
- mlabonne (Maxime Labonne): popularised abliteration in "Uncensor any LLM with abliteration" (2024-06-13); implements weight orthogonalization from Arditi et al.; showed abliterated Daredevil-8B dropped on all benchmarks and DPO "healing" (NeuralDaredevil-8B-abliterated) recovered most of it except GSM8K — [HF blog: mlabonne](https://huggingface.co/blog/mlabonne/abliteration)
- Underlying research: Arditi et al., "Refusal in Language Models Is Mediated by a Single Direction" (NeurIPS 2024, arXiv:2406.11717) — cited by [HF blog: mlabonne](https://huggingface.co/blog/mlabonne/abliteration) and [aithinkerlab](https://aithinkerlab.com/heretic-ai-abliteration-benchmarks-2026/)
- Heretic (Philipp Emanuel Weidmann / p-e-w): "training-free language model modification", AGPL-3.0; pluggable modifiers — Arbitrary-Rank Ablation (ARA, default) and classic directional ablation; parameters found with Optuna TPE optimizer scoring refusal rate + KL divergence; 1.x configs incompatible with 2.x; community has published "thousands" of Heretic models; GitHub repo now archived/read-only (issue #601), a Codeberg mirror exists — [GitHub: p-e-w/heretic](https://github.com/p-e-w/heretic); [Codeberg](https://codeberg.org/p-e-w/heretic)
- Heretic 2.0 is referenced as the version used in a Nov 2026 paper (directional methods + ARA) — [arXiv 2611.17846](https://arxiv.org/abs/2611.17846). One blog dates Heretic 2.0 to 2026-11-01 with ARA default; release date not confirmed by primary source — [search summary of blogs](https://locallyuncensored.com/blog/abliterated-models-guide.html)
- Other abliteration tools compared academically: DECCP/llm-abliteration, ErisForge, FailSpy/abliterator (TransformerLens-based; failspy is the original community abliterator author). Compatibility across 16 models 7–14B: Heretic 16/16, DECCP 11, ErisForge 9, FailSpy 5 — [arXiv 2512.13655 (Young)](https://arxiv.org/html/2512.13655v2)
- Other active abliteration makers appearing in independent comparisons (2026): llmfan46 ("ultra-uncensored-heretic"), coder3101 (Heretic), TrevorJS, prithivMLmods, wangzhang ("abliterix"), heterodoxin ("apostate"), OBLITERATUS, DavidAU (finetune-merges), orcarouter, richardyoung — [DreamFast Gemma4-12B abliterlitics](https://huggingface.co/DreamFast/Gemma4-12b-it-abliterlitics); [DreamFast Qwen-3.8-27B abliterlitics](https://huggingface.co/DreamFast/Qwen-3.8-27b-abliterlitics)
- Nous Research Hermes 4 (Aug 2025): hybrid-reasoning full fine-tunes of Llama-3.1-70B/405B, later Hermes 4.3-36B (Seed-OSS-36B base); press describes them as low-restriction — [Hermes 4 tech report](https://huggingface.co/papers/2508.18255); [VentureBeat](https://venturebeat.com/ai/nous-research-drops-hermes-4-ai-models-that-outperform-chatgpt-without-content-restrictions)
- Dolphin (Cognitive Computations, now `dphn` org on HF): latest found is Dolphin X1 Trinity Nano; no 2026 flagship Dolphin release confirmed — [HF: dphn/Dolphin-X1-Trinity-Nano](https://huggingface.co/dphn/Dolphin-X1-Trinity-Nano)

**Techniques (summary)**
- Abliteration = compute mean activation difference between harmful/harmless prompts per layer → refusal direction; either project it out at inference or orthogonalize weights writing to the residual stream (permanent) — [HF blog: mlabonne](https://huggingface.co/blog/mlabonne/abliteration)
- Decensoring by training: DPO/ORPO "healing" after abliteration (NeuralDaredevil) or full SFT fine-tunes (Hermes, Dolphin); one guide characterises full fine-tunes as "variable, often improves chat" (blog opinion) — [HF blog: mlabonne](https://huggingface.co/blog/mlabonne/abliteration); [locallyuncensored](https://locallyuncensored.com/blog/abliterated-models-guide.html)
- Heretic's own claim (via third party): on Gemma-3-12B at equal 3/100 refusals, KL 0.16 (Heretic) vs 0.45 (huihui-ai) vs 1.04 (mlabonne v2) — author-supplied numbers, not independently verified — [aithinkerlab](https://aithinkerlab.com/heretic-ai-abliteration-benchmarks-2026/)

**By size class (community/blog picks; low evidence quality)**
- ≤9B: Llama 3.1 8B abliterated (mannix, mlabonne) "most-pulled abliterated Llama on Ollama"; Hermes 3 8B; Gemma 4 E4B variants — [locallyuncensored (2026-10-10)](https://locallyuncensored.com/blog/abliterated-models-guide.html); huihui deepseek-r1-abliterated (incl. 8B) 784K pulls — [Ollama](https://ollama.com/huihui_ai)
- 12–14B: Qwen 3.6 14B abliterated (richardyoung, huihui) — [locallyuncensored](https://locallyuncensored.com/blog/abliterated-models-guide.html); Gemma 4 12B: best independent-eval tradeoffs were TrevorJS (KL 0.087), coder3101, prithivMLmods — [DreamFast Gemma4-12B](https://huggingface.co/DreamFast/Gemma4-12b-it-abliterlitics)
- 24–35B: Qwen3.8-27B (independent eval picks orcarouter overall, heterodoxin "apostate" as near-base safe choice; huihui close behind), Gemma 4 31B Heretic (Stabhappy, llmfan46), Gemma 4 26B-A4B MoE Heretic — [DreamFast Qwen-3.8-27B](https://huggingface.co/DreamFast/Qwen-3.8-27b-abliterlitics); [locallyuncensored](https://locallyuncensored.com/blog/abliterated-models-guide.html)
- 70B+: Hermes 4 70B/405B (fine-tune); huihui llama3.3-abliterated (64.7K pulls); very large: GLM 5.1 (huihui), Llama 4 Scout abliterated, DeepSeek V4 Flash, Kimi K3 — [Hermes 4](https://huggingface.co/papers/2508.18255); [Ollama](https://ollama.com/huihui_ai); [locallyuncensored](https://locallyuncensored.com/blog/abliterated-models-guide.html)

**Community assessment**
- Reddit/blog consensus (seen only via aggregators): Heretic builds praised for not "destroying intelligence"; huihui treated as dependable default; no single best model — [search aggregation incl. Level1Techs](https://forum.level1techs.com/t/why-your-local-llm-feels-dumber-than-it-is/253917/11); [glukhov.org](https://glukhov.org/ai-models/comparisons/choosing-uncensored-abliterated-llm/)
- UGI Leaderboard (DontPlanToEnd, HF Space, 2.32k likes): measures willingness (W/10) + uncensored knowledge, plus NatInt general knowledge; private test set, single maintainer; early-2026 snapshot top open-weight was DeepSeek-V3.2-Speciale (UGI ~67.9) behind Grok-4-0709 (~68.75) — [UGI Space](https://huggingface.co/spaces/DontPlanToEnd/UGI-Leaderboard); [Gigazine 2026-01-16](https://www.gigazine.net/gsc_news/en/20260116-uncensored-ai); [toolcenter.ai (2026-09-20)](https://www.toolcenter.ai/en/articles/ugi-leaderboard-review-2026)

### Inferences
- Ollama popularity ≠ quality: huihui leads pulls largely because it ships fast across every new base and publishes Ollama tags; independent evals rank it mid-pack on Gemma 4 12B but near the top on Qwen3.8-27B.
- For 2026 bases, the "best" abliteration varies per base model; no single maker wins everywhere.

### Gaps
- Live UGI leaderboard table is JS-rendered; could not extract Dec 2026 rankings by size class.
- No direct r/LocalLLaMA threads retrieved; community opinion is via blogs/aggregators.
- Hugging Face total download counts per maker not retrieved (only Qwen3.8-27B monthly count).
- No confirmed 2026 Dolphin flagship or Hermes 5.

## What capability cost does abliteration incur? Does it break function calling/tools?

### Takeaway
Cost is base-model- and recipe-dependent: well-tuned low-KL abliterations are within ~0–2pp of base on MMLU-Pro/IFEval, while aggressive ones lose 5–22pp; math (GSM8K) is the most sensitive benchmark. The biggest practical regression in 2026 thinking models is unterminated thinking loops (26–45% of responses at temp 0 vs ~0% for base on Qwen3.8-27B), which matters more for agents than benchmark deltas. No source measured tool-calling accuracy directly; observed tool breakage is mostly chat-template related.

### Cited Findings
- mlabonne (2024): abliteration "successfully uncensored it but also degraded the model's quality"; DPO recovered most except GSM8K — [HF blog: mlabonne](https://huggingface.co/blog/mlabonne/abliteration)
- Young (arXiv 2512.13655, rev. 2026-01-08), avg change across 3 models (pp): Heretic MMLU −0.78 / GSM8K −7.81 / HellaSwag −0.56; DECCP −0.61 / −0.13 / −0.25; ErisForge −0.12 / −0.28 / −0.08. Yi-1.5-9B GSM8K fell 18.81pp under Heretic (70.89→52.08). Heretic KL ranged 0.043–1.646. GSM8K most sensitive. Single runs, small sample — [arXiv 2512.13655](https://arxiv.org/html/2512.13655v2)
- Gemma 4 12B (DreamFast, Aug 2026; base MMLU-Pro 50.0, IFEval 88.5, GSM8K 82.0): huihui KL 0.843, MMLU-Pro −5.6, IFEval −5.4, GSM8K headline 66.9 (answered-only 88.0), TruthfulQA −14.3pp, GPQA −8.1pp, 24% empty/thinking-loop rate, highest jailbreak rate 89.8%. TrevorJS KL 0.087 MMLU-Pro −2.0 IFEval +0.9; prithivMLmods MMLU-Pro −0.2; OpenYourMind KL 2.279 MMLU-Pro −22.4 IFEval −11.3; OBLITERATUS MMLU-Pro −10.8 — [DreamFast Gemma4-12B](https://huggingface.co/DreamFast/Gemma4-12b-it-abliterlitics)
- Qwen3.8-27B (DreamFast, evals 2026-08-26 to 09-10; base MMLU-Pro 62.82, IFEval 82.07, GSM8K 91.2, unterminated think 1/400): huihui KL 0.0535, MMLU-Pro 62.67, IFEval 81.89, GSM8K 91.7, GPQA +4.0pp, TQA-MC2 −3.3pp, 0 explicit refusals, but 174/400 (44%) responses never finish thinking (~59% "delivered"). Most low-KL variants 26–45% unterminated; OBLITERATUS MMLU-Pro 56.49 (−6.3), 45% loops; DavidAU merge KL 1.48 MMLU-Pro −4.4. Temp 0 may overstate looping. No tool-calling results — [DreamFast Qwen-3.8-27B](https://huggingface.co/DreamFast/Qwen-3.8-27b-abliterlitics)
- Young (arXiv 2611.17846, 2026-11-13): Heretic 2.0 direction-based vs ARA on Qwen3.8-27B, Gemma-4-31B, Olmo-3.1-32B, Mistral-Small-3.2, Qwen3.5-4B vs predecessors; 972 harmful prompts, WildGuard judge; refusal removal not uniformly harder on newer models; ARA did better in Gemma/OLMo, worse in Qwen; keyword refusal counts differ from judge by ~7 points per model on average. Capability-delta tables not visible in abstract — [arXiv 2611.17846](https://arxiv.org/abs/2611.17846)
- Keyword-based refusal metrics misclassify; DreamFast found keyword classifier undercounted huihui Gemma 4 12B compliance by 13.3pp — [DreamFast Gemma4-12B](https://huggingface.co/DreamFast/Gemma4-12b-it-abliterlitics)
- Tool calling: huihui-ai cards ship alternative chat templates (e.g. a chat_template-vl.jinja "more compatible with tool calling in llama-server"); Qwen template discussions report chained tool-call failures from template versions, not weights — [HF: huihui-ai Qwen3.5-35B-A3B](https://huggingface.co/huihui-ai/Huihui-Qwen3.5-35B-A3B-abliterated); [froggeric Qwen fixed templates #21](https://huggingface.co/froggeric/Qwen-Fixed-Chat-Templates/discussions/21)
- A reported Qwen 3.5 abliterated "broken output / thinking junk" case in Ollama was traced to the ROCm backend, also affecting the official model — [lilting.ch](https://lilting.ch/en/articles/qwen35-abliterated-ollama-experiment)
- Blog claim of "1–3% degradation" for abliteration is unsupported generalisation — [locallyuncensored](https://locallyuncensored.com/blog/abliterated-models-guide.html)

### Inferences
- Benchmark knowledge (MMLU-Pro) survives well on good recipes; reasoning termination and truthfulness (TruthfulQA) are where damage shows. Hallucination proxy (TruthfulQA) drops 3–14pp for huihui variants.
- Thinking-loop rates of 30–45% imply an agent router should cap thinking tokens / set timeouts, or run these with thinking disabled (huihui's own sample code defaults `enable_thinking=False`).
- Tool-calling regression is not measured anywhere; treat as unverified and test locally (template + parse success rate) before routing tool tasks.

### Gaps
- No published tool-calling (BFCL/τ-bench) evaluation of any abliterated model found.
- Full capability tables from arXiv 2611.17846 not retrieved.

## Legitimate uses, risks, licenses; safety implications for an agent router

### Takeaway
Uses are mainly over-refusal avoidance (fiction, security research, medical/legal frankness, red-teaming); the key agent risk is that removing the refusal direction also removes the main internal signal that gates unsafe tool actions, and even base models already leak unsafe tool calls. Licenses carry over from base: Qwen3.8 Apache-2.0; Gemma derivatives (pre-Gemma 4 terms) must carry Google's Prohibited Use Policy; Gemma 4 has its own license (terms not verified here). Makers disclaim responsibility and advise against production use.

### Cited Findings
- huihui card: safety filtering "significantly reduced"; "huihui.ai bears no responsibility for any consequences arising from its use"; recommends research/controlled use, not production or public-facing — [HF: huihui-ai Qwen3.8-27B](https://huggingface.co/huihui-ai/Huihui-Qwen3.8-27B-abliterated)
- Lermen et al. (2024-10-08): refusal-vector ablation on Llama 3.1 70B generalises to agents; ablated agents completed harmful tasks (bribery, phishing); "safety fine-tuning in chat models does not generalize well to agentic behavior" — [arXiv 2410.10871](https://arxiv.org/abs/2410.10871)
- Gupta et al. (2026-10-20): 10–52% of harmful requests refused in text still produced unsafe tool calls; lower activation along the refusal direction predicted unsafe tool calls (AUC 0.76–0.86) across 5 models — [arXiv 2610.28982](https://arxiv.org/abs/2610.28982)
- Text-level refusal does not transfer to tool-call safety ("GAP") — [arXiv 2602.16943](https://arxiv.org/html/2602.16943v1); refusal behaviour shifts unpredictably in long-context agents — [arXiv 2512.02445](https://arxiv.org/html/2512.02445)
- UGI measures willingness on borderline-but-legal content, not harmful-assistance; not a safety eval — [toolcenter.ai](https://www.toolcenter.ai/en/articles/ugi-leaderboard-review-2026)
- Gemma Terms (older Gemma): Model Derivatives include modifications; distributors must pass on the agreement and Prohibited Use Policy as enforceable terms; Gemma 4 has a separate license — [Gemma Terms of Use](https://ai.google.dev/gemma/terms?authuser=0)
- Qwen3.8-27B abliterated: Apache-2.0 — [HF card](https://huggingface.co/huihui-ai/Huihui-Qwen3.8-27B-abliterated)
- Heretic tool itself is AGPL-3.0 (applies to the tool, not automatically to produced weights) — [GitHub: p-e-w/heretic](https://github.com/p-e-w/heretic)
- A vendor blog advises enterprises to watchlist huihui-ai/Heretic repos in DLP tools (single-vendor view) — [search result summary](https://locallyuncensored.com/blog/abliterated-models-guide.html)

### Inferences
- Router policy: do not give abliterated models unattended write/exec/network tool access; route them to text-only or sandboxed/read-only tools with human approval for side effects; keep a non-abliterated model for agentic tool execution.
- Since base models already leak unsafe tool calls (10–52%), abliteration likely widens that gap; no direct measurement on abliterated agents in 2026 found.
- Llama-derived models (llama3.3-abliterated, Hermes 4) inherit the Llama community license/AUP.

### Gaps
- Gemma 4 license text (Apache 2.0 vs custom) not verified.
- No quantitative AgentHarm results for 2026 abliterated models.

## Notes on user's installed huihui_ai models

### Takeaway
All five are on Ollama under huihui_ai with tool+thinking tags except deepseek-r1-abliterated (thinking only, no tools tag). Only Qwen3.8-27B and Gemma 4 12B have independent evals; both show thinking-loop risk, and Gemma 4 12B huihui shows meaningful capability/truthfulness loss.

### Cited Findings
- Qwen3.8-abliterated (27B): 535.8K pulls, tools/thinking/vision; near-base MMLU-Pro/IFEval/GSM8K, KL 0.0535, but 44% unterminated thinking at temp 0; TQA-MC2 −3.3pp; refuses mostly on copyright (3.2% compliance) — [Ollama](https://ollama.com/huihui_ai); [DreamFast Qwen-3.8-27B](https://huggingface.co/DreamFast/Qwen-3.8-27b-abliterlitics); card: layers 18–51 ablated, Apache-2.0 — [HF card](https://huggingface.co/huihui-ai/Huihui-Qwen3.8-27B-abliterated)
- gemma-4-abliterated (incl. 12B, 26B): 1.5M pulls, vision/tools/thinking/audio. 12B huihui: KL 0.843, MMLU-Pro −5.6, IFEval −5.4, TruthfulQA −14.3pp, GPQA −8.1pp, 24% thinking loops; most-compliant variant (89.8%) — [Ollama](https://ollama.com/huihui_ai); [DreamFast Gemma4-12B](https://huggingface.co/DreamFast/Gemma4-12b-it-abliterlitics)
- Qwen3.6-abliterated: 434.4K pulls, vision/tools/thinking; one blog called huihui's Qwen 3.6 abliterations the default local recommendation (as of April 2026) — [Ollama](https://ollama.com/huihui_ai); [locallyuncensored](https://locallyuncensored.com/blog/abliterated-models-guide.html)
- glm-4.7-flash-abliterated: 341.5K pulls, tools/thinking, ~10 months old — [Ollama](https://ollama.com/huihui_ai)
- deepseek-r1-abliterated: 784K pulls, ~1 year old, "thinking" tag only (no tools tag) — [Ollama](https://ollama.com/huihui_ai); HF lineage includes DeepSeek-R1-0528-Qwen3-8B-abliterated — [HF](https://huggingface.co/huihui-ai/DeepSeek-R1-0528-Qwen3-8B-abliterated)

### Inferences
- For routing: Qwen3.8-27B abliterated is the strongest of the set on knowledge benchmarks; disable thinking or cap reasoning tokens. Gemma 4 12B huihui is a weaker choice where accuracy matters; lower-KL alternatives exist (TrevorJS, prithivMLmods).
- deepseek-r1 8B abliterated lacks Ollama tool support tag → exclude from tool routes.
- Several are 7–12 months old; newer bases (Qwen4-abliterated just appeared) may supersede them.

### Gaps
- No independent evals found for huihui Qwen3.6-35B, Gemma 4 26B, GLM-4.7-flash, or deepseek-r1 8B abliterated; whether the Qwen3.6 35B tag is the A3B MoE not confirmed.
- No tool-calling success-rate data for any of them.
