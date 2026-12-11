# Leading Image- and Video-Generation Models, December 2026 (closed and open-weight)

Research date: 2026-12-11. Leaderboard figures come from pages fetched on that date unless noted. Artificial Analysis (AA) pages carry no explicit snapshot date; the newest model on them is dated Dec 2026. Many 2026 model names below (GPT Image 2.6, Nano Banana 3, FLUX 3.1, Wan 3.0, MiniMax H3, etc.) post-date the researcher's training data, so they are reported only as the sources state them. Where a figure came only from aggregator or SEO blogs, it is flagged as such.

## What do the Artificial Analysis Text-to-Image / Text-to-Video arenas and the LMArena (now "Arena") image arena show currently?

### Takeaway
OpenAI's GPT Image 2.5 and 2.6 ("Sunburst" and "Flare" variants) lead both the AA text-to-image board and the Arena text-to-image board. Google Nano Banana 3 (released 8 Dec 2026), Microsoft MAI-Image-2.7, BFL FLUX 3.1 and Grok Imagine Image 2.0 form the next tier. Video is much closer: the AA with-audio text-to-video board has a dozen models within about 30 Elo (1144 to 1176). Sapiens AI "Agnes Video 3.0 Preview", Utopai X and Alibaba Wan 3.0 sit at the top. OpenAI Sora is gone, and Google's newest video line is "Gemini Omni Flash".

### Cited Findings
**AA Text-to-Image (AA-Image-T2I v2.1, Overall), top entries (Elo; release; creator API price per 1k images at 1024²)** — [Artificial Analysis T2I leaderboard](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- 1 GPT Image 2.6 Sunburst (max), OpenAI: 1266; Nov 2026; $210.72
- 2 GPT Image 2.6 Flare (max), OpenAI: 1228; Nov 2026; $210.72
- 3 GPT Image 2.5 Sunburst (max): 1227; Sep 2026; $210.72
- 4 GPT Image 2.5 Flare (max): 1213; Sep 2026
- 5 Nano Banana 3, Google: 1212; Dec 2026; $33.60
- 6 MAI-Image-2.7, Microsoft AI: 1206; Nov 2026; $34.82
- 7 GPT Image 2 (high): 1198; Apr 2026; $211
- 8/9 FLUX 3.1 Image (Fast / Quality), Black Forest Labs: 1186 / 1183; Dec 2026; $15 / $30
- 10 Kling Image 4.0: 1177; Nov 2026; $63
- 11 Nano Banana 2.1: 1171; Oct 2026; $33.60
- 13 Grok Imagine Image 2.0 (listed creator "SpaceXAI"): 1167; Aug 2026; $60
- 14 MAI-Image-2.7-Flash: 1161; $10.24
- 15 Canva Craft: 1154; Oct 2026; $30
- 17 Seedream 5.5, ByteDance Seed: 1133; Nov 2026; $20
- 18 Muse Image, Meta: 1126; Jul 2026; $10
- 21 Nano Banana Pro (Gemini 3 Pro Image): 1117; Nov 2025; $134
- 22 FLUX 3 Image: 1116; Oct 2026; $48
- 25 Seedream 5.0 Pro: 1102; Jul 2026; $90
- No open-weights model is in the AA top 25. The page FAQ names the top open-weights models as Ming-Image-0.2-Design (InclusionAI, 1094, rank 26), H3-Image (MiniMax, 1065) and Qwen-Image-2.1 (Alibaba, 1046) — [AA T2I](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- A news report says Nano Banana 3 debuted at #4 with 1212 on 9 Dec. The fetched page shows it at #5 with the same score, behind four GPT Image entries — [Crypto Briefing](https://cryptobriefing.com/google-nano-banana-3-ranks-fourth/)

**AA open-weights T2I list (Elo; release)** — [AA T2I, open-weights filter](https://artificialanalysis.ai/image/leaderboard/text-to-image?open-weights=true)
- Ming-Image-0.2-Design 1094 (Nov 2026); H3-Image (MiniMax) 1065 (Nov 2026); Qwen-Image-2.1 1046 (Sep 2026); FLUX 3 Image Klein 1038 (Oct 2026); Bria Fibo 2.0 1035 (Oct 2026); Ideogram 4.0 (Quality) 1024 (Jun 2026, shown with an HF badge); FLUX.2 [dev] 1000 (Nov 2025); NVIDIA Cosmos3-Super-Text2Image 985–995 (May 2026); HiDream-O1-Image 979 (May 2026); Z-Image Turbo 935 (Dec 2025); FLUX.2 [klein] 9B 930 / 4B 836 (Jan 2026); Qwen Image 911 (Aug 2025); FLUX.1 [dev] 809; FLUX.1 [schnell] 743.
- Caveat: "open weights" was inferred from Hugging Face badges on the page, and licenses aren't shown. Ideogram 4.0 being open-weight is surprising and unverified.

**Arena (formerly LMArena) Text-to-Image, dated 8 Dec 2026, 7,281,712 total votes** — [arena.ai text-to-image](https://arena.ai/leaderboard/text-to-image)
- 1 GPT-Image-2.5 Sunburst 1429; 2 GPT-Image-2.6 Sunburst (Medium) 1415; 3 GPT-Image-2.5 Flare 1399; 4 GPT-Image-2 (Medium) 1381; 5 MAI-Image-2.7 1377; 6 GPT-Image-2.6 Flare (Medium) 1375; 7 Gemini Nano Banana 3 1356; 8 MAI-Image-2.6 1329; 9 Grok Imagine Image 2.0 1317; 10 Nano Banana 2.1 1305; 11 Reve 2.1 1302; 12 Seedream 5.5 1296; 14 Reve 2.0 1268; 15 Meta Muse Image 1265.
- Arena labels Qwen-Image-2.1 "Best open model", at 86% of the frontier score — [arena.ai](https://arena.ai/leaderboard/text-to-image)
- A secondary tracker reported the 29 Nov board's image-edit leader as GPT-Image-2.5 Sunburst at 1519 — [whatisthelatest.ai](https://whatisthelatest.ai/leaderboards/) (secondary; the Arena edit board was not fetched directly)

**AA Text-to-Video (AA-Video-T2V v2.1, With Audio) (Elo; release; price per minute at 1080p where offered)** — [AA T2V leaderboard](https://artificialanalysis.ai/video/leaderboard/text-to-video)
- 1 Agnes Video 3.0 Preview (Sapiens AI) 1176; Dec 2026; $4.80
- 2 Utopai X (Utopai Studios) 1173; Sep 2026; no API
- 3 Wan 3.0 (Alibaba) 1171; Aug 2026; $12.00
- 4 MiniMax H3 (768p) 1162; Jul 2026; $4.80 (HF badge)
- 5 Hyperflow H3 (Video Rebirth) 1156; Sep 2026; API "coming soon" (HF badge)
- 6 Dreamina Seedance 2.5 (ByteDance) 1150; Jul 2026; $34.12
- 7 MAGI-2 (Sand.ai) 1150; Nov 2026; $4.80
- 8 FLUX 3 Max (fal/BFL) 1150; Oct 2026; $8.70
- 9 Gemini Omni Flash 1.2 (Google) 1149; Nov 2026; $6.26
- 10 HeyGen Video 1: 1148; Oct 2026; $2.40
- 12 Kling 4.0: 1144; Oct 2026; $12.60
- 14 SkyReels V4: 1134; 15 Seedance 2.0: 1133 (Mar 2026); 17 Pika H3 Flex: 1121 ($2.10, HF badge); 21 Grok Imagine Video 1.5 (SpaceXAI): 1050 (May 2026, $15); 23 PixVerse V6 Max: 1041
- LTX-2.x models sit far lower, at Elo 828–935.
- Silent board (AA-Video-T2V-Silent v2.1), top 5: Utopai X 1144, MAGI-2 1144, HeyGen Video 1 1144, MiniMax H3 Max 1139, FLUX 3 Max 1138. Top open: Hyperflow H3 1137, MiniMax H3 1128, Pika H3 Flex 1096 — [AA T2V](https://artificialanalysis.ai/video/leaderboard/text-to-video)
- Earlier snapshots had different leaders: a scrape dated 2 Sep 2026 had Gemini Omni Flash first (1238), then Wan 3.0 (1237) — [benchmarklist.com](https://benchmarklist.com/arenas/artificial_analysis_text_to_video/). In Aug 2026, invideo reported Gemini Omni Flash leading at 1245 — [invideo](https://invideo.io/blog/best-ai-video-model/). Elo scales were evidently re-based between v-versions, so don't compare across snapshots.

### Inferences
- In image generation OpenAI clearly leads on both arenas, by a margin of 40–55 Elo on AA. Below that the field is crowded.
- In video there is no clear winner. Ranks 1–12 are within roughly ±15 Elo, which is close to noise. Pick on price, audio, length and API access rather than on rank.
- Veo 3.1, Runway and Luma do not appear in the fetched AA top 25 with-audio list. They have either been overtaken or are not benchmarked under v2.1.

### Gaps
- No direct fetch of the Arena image-edit or text-to-video boards.
- The AA pages have no explicit snapshot date, and the AA category boards (text rendering, photoreal, UI/UX) returned no leaders in the fetched text.
- "MiniMax H3 open weights" and "Ideogram 4.0 open weights" rest only on HF badges and need model-card confirmation.

## Which model is best for each use (photoreal, text-in-image, editing, design/logos/vector, short video, video with audio, local/offline)?

### Takeaway
- **Photoreal and general images:** GPT Image 2.6 or 2.5 for top quality; Nano Banana 3 or MAI-Image-2.7 for about 1/6 of the price.
- **Editing:** GPT Image 2.5 leads the Arena edit board, and Nano Banana 3 adds layer and object editing.
- **Text and logos:** Ideogram for raster text; Recraft V4.1 for native SVG. Nano Banana 3 reportedly also outputs layered SVG.
- **Video with audio:** Agnes Video 3.0, Wan 3.0, MiniMax H3, Seedance 2.5 or Gemini Omni Flash.
- **Local:** FLUX.2 [klein] / FLUX 3 Klein, Qwen-Image-2.1 or Z-Image Turbo for images; Wan 2.2 (Apache 2.0) or LTX-2.5 (only open model with audio) for video.

### Cited Findings
- **Photoreal and overall image quality:** GPT Image 2.6 Sunburst (max) is #1 on AA at 1266. It is also the most expensive at $210.72/1k images (max setting) — [AA T2I](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- **Cheapest of the top tier:** Nano Banana 3 costs $33.60/1k and MAI-Image-2.7 $34.82/1k, within about 55 Elo of #1. FLUX 3.1 Fast costs $15/1k at 1186 Elo — [AA T2I](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- **Nano Banana 3 (released 8 Dec 2026, GA):** object-level editing, editable layers, transparent backgrounds, and editable text. It generates natively at 1K/2K with upscaling to 4K/8K. It can output a layered SVG with text kept as editable elements. Every image carries a SynthID watermark and C2PA credentials. It ships in the Gemini app, Search, Flow and Pics, and in the Gemini API as `gemini-nano-banana-3` — [9to5Google](https://9to5google.com/2026/12/08/nano-banana-3-launch/); [Free Press Journal](https://www.freepressjournal.in/tech/google-launches-nano-banana-3-with-precise-image-editing-editable-text-8k-upscaling-whats-new); [letsdatascience](https://letsdatascience.com/news/google-releases-nano-banana-3-with-layer-editing-across-gemi-4ea38cab)
- **Editing:** GPT-Image-2.5 Sunburst reportedly leads the Arena image-edit board at 1519 — [whatisthelatest.ai](https://whatisthelatest.ai/leaderboards/) (secondary)
- **Design, logos and vector:** Recraft V4.1 is the only native-SVG generator found. API pricing: raster $0.035, vector $0.08, Pro vector $0.30. V4 pricing: raster $0.04, vector $0.08, Pro $0.25, Pro vector $0.30 — [Recraft V4.1 API docs](https://www.recraft.ai/docs/api-reference/models/recraft-v4-1); [Recraft V4 docs](https://www.recraft.ai/docs/recraft-models/recraft-V4)
- A logo-focused review puts Recraft V4's first-try text accuracy at about 85–90% and rates Ideogram slightly better at text. Ideogram outputs raster only — [best-ai-logo-generator.com](https://best-ai-logo-generator.com/blog/recraft-vs-ideogram/) (unverified secondary)
- **Ideogram 4.6 API:** about $0.03 Low, $0.06 Medium, $0.10 High per prompt-only image — [apiscout.dev](https://apiscout.dev/guides/flux-vs-ideogram-vs-recraft-image-gen-api-2026) (secondary)
- **UI/UX design:** Canva Craft (Oct 2026) ranks #15 overall on AA at $30/1k. AA has a UI/UX design category, but no leader was extractable — [AA T2I](https://artificialanalysis.ai/image/leaderboard/text-to-image); [AA UI/UX category](https://artificialanalysis.ai/image/leaderboard/text-to-image?category=uiux_design)
- **Ming-Image-0.2-Design (InclusionAI)** is the top open-weights T2I model at Elo 1094, and its name suggests a design focus — [AA open weights](https://artificialanalysis.ai/image/leaderboard/text-to-image?open-weights=true)
- **Midjourney:** V8 alpha came out 17 Mar 2026. V8.1 followed (sources disagree on whether it became default 30 Apr or 10 Jun), and V8.2 was reported standard on 24 Jul 2026. V8.1 added a 10-second, 60 fps video mode. The official API was still in "limited rollout" as of May 2026, and third-party resellers (CometAPI) are unofficial. Midjourney is absent from both arenas' fetched top lists — [wavespeed.ai](https://wavespeed.ai/blog/posts/what-is-midjourney-v8-features-pricing-how-to-use-2026); [oracore.dev](https://oracore.dev/en/news/midjourney-v8-2k-video-10-dollar-month-en); [Atlas Cloud](https://www.atlascloud.ai/models/midjourney/v8.1/text-to-image) (all secondary)
- **Video with audio:** every model on the AA with-audio board generates audio. The cheapest high-ranked options are Agnes Video 3.0 Preview ($4.80/min, 1176), MiniMax H3 ($4.80/min, 1162), MAGI-2 ($4.80/min, 1150) and HeyGen Video 1 ($2.40/min, 1148) — [AA T2V](https://artificialanalysis.ai/video/leaderboard/text-to-video)
- **Sora:** OpenAI shut down the Sora app on 26 Apr 2026 and the Sora API on 24 Sep 2026, with no successor announced — [digitalapplied](https://www.digitalapplied.com/blog/ai-video-generation-omni-vs-sora-vs-veo-3); [buildmvpfast](https://www.buildmvpfast.com/blog/ai-video-generation-api-sora-veo-runway-developer-2026) (secondary relays of OpenAI's notice)
- **Google video:** Veo 3.1 comes in Lite, Fast and Quality tiers. Google now steers new work to Gemini Omni Flash, and one source says Veo 3.1 is API-only via Vertex AI while the Gemini API serves Omni Flash. Reported Veo 3.1 prices vary: Lite about $0.05–0.08/s, Fast about $0.10–0.30/s, Standard about $0.40–0.60/s — [cloudzero](https://www.cloudzero.com/blog/veo-3-pricing/); [tokenmix](https://tokenmix.ai/blog/ai-video-generation-api) (secondary, conflicting)
- **Local video:** Wan 2.2 (Apache 2.0) is the common default. HunyuanVideo 1.5 is best for motion and faces but has no audio, and its license excludes the EU, UK and South Korea. LTX-2.x is the only open model with synchronized audio — [insiderllm](https://insiderllm.com/guides/local-ai-video-generation/); [vdf.ai](https://vdf.ai/blog/best-local-video-generation-models/)

### Inferences
- **For an agent router, a sensible default:**
  - Nano Banana 3 for general images and editing (quality per dollar).
  - GPT Image 2.6 as the premium tier.
  - Recraft V4.1 vector for logos/SVG.
  - FLUX 3.1 Fast as the cheap tier.
  - A local FLUX.2 klein / Qwen-Image-2.1 / Z-Image Turbo as the offline fallback.
  - For video: MiniMax H3 or Agnes ($4.80/min) as the cheap tier, Wan 3.0 or Seedance 2.5 as quality tiers, and local Wan 2.2 / LTX-2.5 offline.
- AA lists Runway, Luma and Pika (except Pika H3 Flex), Hailuo's older lines and Veo 3.1 outside the with-audio top 25. They remain usable products but are no longer leaders.

### Gaps
- No primary source fetched for Runway (Gen-4.5 or later), Luma (Ray), Kling 4.0 specs, Seedance length/resolution, HiDream licensing, or Stable Diffusion 3.5 / Stability's 2026 status.
- No per-category (text rendering, photoreal) arena winners were obtained.
- Maximum clip lengths and resolutions for most closed video models were not verified.
- No UI/mockup-specific generators were researched (e.g. Google Stitch, v0, Figma Make). Canva Craft is the only design-branded model found on the arena.

## Which open models run on an AMD Radeon RX 9070 XT 16 GB (ROCm/Vulkan, Windows) via ComfyUI, at what speed and quantization?

### Takeaway
The RX 9070 XT is officially supported by AMD's ROCm builds for ComfyUI. AMD's March 2026 guide covers Linux, plus Windows via WSL; native Windows PyTorch-ROCm (7.2.1) also exists. There are hardly any 9070 XT-specific timings. The best data points are FLUX.1-dev fp8 1024² at 40 steps in about 34 s (2025-era), and AMD guidance of `--reserve-vram 3` for 16 GB. Open video models that fit 16 GB need GGUF Q4–Q5 quants plus offloading. No AMD timings for Wan or LTX were found.

### Cited Findings
- **AMD ROCm blog, "Getting Started with ComfyUI on AMD Radeon RX 9000 Series" (9 Mar 2026, ROCm 7.1):**
  - Lists the RX 9070 XT as supported and covers native Linux. For Windows it points to a WSL guide.
  - Benchmarks were on a Radeon AI PRO R9700 32 GB, not the 9070 XT: SDXL 1024², 20 steps in about 5.2 s (4.5–4.6 it/s); Wan 2.2 5B T2V at about 25 s per frame with tiled VAE.
  - Tips: for 16 GB, `--reserve-vram 3`; for stability, `--disable-smart-memory`; for VAE problems, `--fp32-vae` or `--cpu-vae`; set `PYTORCH_HIP_ALLOC_CONF=expandable_segments:True` and `HSA_ENABLE_SDMA=0`.
  - Source: [AMD ROCm Blogs](https://rocm.blogs.amd.com/artificial-intelligence/comfyui-radeon-9000/README.html)
- **Native Windows:** AMD's PyTorch-on-Windows package, based on ROCm 7.2.1, supports the RX 9070/9070 XT, with ComfyUI core working. The guide says ComfyUI image generation is 25–40% slower on AMD — [freakyjolly](https://freakyjolly.com/amd-gpu-for-ai-rocm-ollama-comfyui/) (secondary)
- **FLUX.1-dev on a 9070 XT** (1024², 40 steps): fp8 took 34.42 s and default weight dtype 45.64 s. The poster claims that with workarounds it beats an RTX 4080 / 5070 Ti (unverified) — [ROCm GitHub issue #4846](https://github.com/ROCm/ROCm/issues/4846)
- **Earlier Windows HIP-SDK report:** 3–6x slower than an RTX 3070. SDXL hit OOM without tiled VAE and took 32 s with it — [ComfyUI issue #7332](https://github.com/Comfy-Org/ComfyUI/issues/7332) (early 2025; likely superseded by ROCm 7.x)
- **Open video model VRAM and quantization** — [insiderllm local video guide, updated 9 Dec 2026](https://insiderllm.com/guides/local-ai-video-generation/)
  - **Wan 2.2:** TI2V-5B GGUF Q4_K_M is 3.4 GB and Q8 5.4 GB. A14B (MoE with two experts) is 9.7 GB per expert at Q4 and 15.4 GB at Q8. Output is 720p/24 fps, about 5 s. Tests: A14B Q4 with a 4-step LoRA took 5.1 min/clip on an RTX 3060 and 1.9 min on a 3090. License Apache 2.0.
  - **LTX-2.5:** 22B DiT plus a Gemma 4 12B text encoder, with native synchronized audio. Lightricks gives a minimum of 32 GB. Community GGUF distilled builds are Q4_K_M 12.2 GB and Q8 22.7 GB; ComfyUI int8 is 21.5 GB. Tests: Q4 took 4.7 min/clip on a 3060 and 1.6 min on a 3090. License: free under $10M annual revenue.
  - **HunyuanVideo 1.5:** 8.3B. Publisher minimum is 14 GB with offload (ComfyUI docs say 24 GB). Output 480p/720p, 1080p via super-resolution, about 5 s. The license excludes the EU, UK and South Korea.
  - **Mochi 1:** Apache 2.0, 480p/30 fps, about 5.4 s, under 20 GB in ComfyUI.
  - **Kandinsky 5.0 Video Lite (2B):** MIT, said to work on 12 GB.
  - **MiniMax H3 (33B):** smallest int8 build is 42.5 GB. The license excludes the US, EU, UK and South Korea.
  - The page contains no AMD/ROCm data.
- Wan 2.2 14B reportedly fits 16 GB as Q5_K_M GGUF at 720p — [vdf.ai](https://vdf.ai/blog/best-local-video-generation-models/) (secondary)
- Wan 2.6, 2.7 and 3.0 are API-only with no open weights — [insiderllm](https://insiderllm.com/guides/local-ai-video-generation/)
- **Open image candidates:** FLUX.2 [klein] 4B/9B (Jan 2026), FLUX 3 Image Klein (Oct 2026), Z-Image Turbo, Qwen-Image-2.1, HiDream-O1-Image and Ming-Image-0.2-Design are all listed open-weight on AA — [AA open weights](https://artificialanalysis.ai/image/leaderboard/text-to-image?open-weights=true)

### Inferences
- On a 16 GB 9070 XT, the realistic options are:
  - **Images:** FLUX.2 klein 4B/9B or FLUX 3 Klein (fp8/bf16), Z-Image Turbo, Qwen-Image-2.1 as fp8 or GGUF Q4–Q6, and SDXL. Expect roughly 5–15 s for SDXL-class models and 30–45 s for FLUX.1-dev-class models at 40 steps, extrapolating from the R9700 and the 2025 9070 XT thread.
  - **Video:** Wan 2.2 TI2V-5B (comfortable) or A14B at Q4/Q5 GGUF with a lightning LoRA, and LTX-2.5 distilled Q4 GGUF with text-encoder offload. Expect minutes per 5 s clip, likely slower than a 3090 on ROCm.
- Linux or WSL with ROCm 7.x is still the safer path. Native Windows ROCm works but is younger. Vulkan backends (stable-diffusion.cpp / sd.cpp-based) are an alternative, but no benchmarks were found.

### Gaps
- No 2026 9070 XT benchmark for Wan, LTX, Qwen-Image, FLUX.2 or Z-Image was found.
- No Vulkan (sd.cpp) speed data was found.
- Whether ComfyUI-GGUF and attention optimizations (FlashAttention or SageAttention equivalents on RDNA4) work on native Windows ROCm was not verified.
- Qwen-Image-2.1 and Ming-Image license and parameter counts were not fetched.

## Which models have APIs an agent router could call (OpenAI-compatible or otherwise), and at what cost?

### Takeaway
Only OpenAI's GPT Image is natively on the OpenAI Images/Responses API shape. Google (Gemini API / Vertex), Black Forest Labs, Recraft, ByteDance, MiniMax, Kling, Alibaba and others have their own REST APIs, and many are also reachable through aggregators (fal, Replicate, CometAPI, kie.ai, etc.). Image prices span about $10–$211 per 1k images. Video prices span about $2–$34 per minute on AA's creator-API numbers.

### Cited Findings
- **GPT Image 2.6 (Flare and Sunburst):**
  - Token pricing is reportedly $5/M text input, $8/M image input and $30/M image output; cached input is $1.25 text / $2 image.
  - Estimated per image at 1024²: about $0.025 low, $0.043 medium, $0.053 high.
  - Caveats: 2.6 can use 3.3–4.2x more output tokens than 2.5 on some runs, and caching may apply only to the Responses API image tool.
  - Sources: [Puter](https://developer.puter.com/tutorials/openai-api-pricing/); [aipricing.guru](https://www.aipricing.guru/news/openai-gpt-image-2-6-gpt-6-cyber-api-pricing-november-2026/); [kie.ai](https://kie.ai/blog/gpt-image-2-6-pricing); [layer3labs](https://www.layer3labs.io/guides/gpt-image-2-6-pricing) (secondary)
  - AA's benchmark at the "max" setting costs $210.72/1k — [AA T2I](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- **Nano Banana 3:** Gemini API `gemini-nano-banana-3`, about $0.0336/image at 1K, $0.113 at 4K, $0.34 at 8K. Batch is half price; there is no free API tier (secondary; the official post gives no pricing) — [9to5Google](https://9to5google.com/2026/12/08/nano-banana-3-launch/); [penchan.co](https://penchan.co/en/ai/gemini/nano-banana-3/). AA lists $33.60/1k — [AA](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- **Other image APIs (AA creator-API prices per 1k images):**

  | Model | Price per 1k images |
  |---|---|
  | FLUX 3.1 Fast | $15 |
  | FLUX 3.1 Quality | $30 |
  | FLUX 3 | $48 |
  | MAI-Image-2.7 | $34.82 |
  | MAI-Image-2.7-Flash | $10.24 |
  | Kling Image 4.0 | $63 |
  | Grok Imagine Image 2.0 | $60 |
  | Seedream 5.5 | $20 |
  | Meta Muse Image | $10 |
  | Canva Craft | $30 |
  | Nano Banana Pro | $134 |

  Source: [AA T2I](https://artificialanalysis.ai/image/leaderboard/text-to-image)
- **Recraft V4.1 API:** $0.035 raster, $0.08 SVG, $0.30 Pro SVG — [Recraft docs](https://www.recraft.ai/docs/api-reference/models/recraft-v4-1)
- **Midjourney:** no generally available official API (limited rollout as of May 2026). Unofficial resellers exist — [wavespeed.ai](https://wavespeed.ai/blog/posts/what-is-midjourney-v8-features-pricing-how-to-use-2026); [CometAPI](https://www.cometapi.com/midjourney-v8/)
- **Video APIs (AA creator price per minute):**

  | Model | Price per minute |
  |---|---|
  | Agnes Video 3.0 Preview | $4.80 |
  | Wan 3.0 | $12.00 |
  | MiniMax H3 | $4.80 |
  | MiniMax H3 Max (via fal) | $9.60 |
  | Seedance 2.5 | $34.12 |
  | Seedance 2.5 Flash 720p | $9.00 |
  | MAGI-2 | $4.80 |
  | FLUX 3 Max (fal) | $8.70 |
  | Gemini Omni Flash 1.2 | $6.26 |
  | HeyGen Video 1 | $2.40 |
  | Kling 4.0 | $12.60 |
  | Pika H3 Flex | $2.10 |
  | Grok Imagine Video 1.5 | $15.00 |
  | PixVerse V6 Max | $7.47 |
  | Utopai X | no API |
  | Hyperflow H3 | API "coming soon" |

  Source: [AA T2V](https://artificialanalysis.ai/video/leaderboard/text-to-video)
- **Veo 3.1:** Vertex AI. Reported per-second prices vary by tier and source (about $0.05–0.60/s) — [cloudzero](https://www.cloudzero.com/blog/veo-3-pricing/); [tokenmix](https://tokenmix.ai/blog/ai-video-generation-api); [crazyrouter](https://crazyrouter.com/en/blog/ai-video-generation-api-pricing-comparison-2026) (secondary, conflicting)
- **Sora API:** discontinued 24 Sep 2026 — [digitalapplied](https://www.digitalapplied.com/blog/ai-video-generation-omni-vs-sora-vs-veo-3)

### Inferences
- A router can cover nearly everything with three adapter types:
  - the OpenAI Images/Responses shape (GPT Image; also many OpenAI-compatible gateways that proxy other image models);
  - the Gemini `generateContent` API (Nano Banana, Omni Flash);
  - a generic async job-queue adapter (fal/Replicate-style submit-then-poll) for FLUX, Recraft, Seedream, Kling, MiniMax, Wan and the other video models.
- Video is inherently async (submit, poll, download), so OpenAI chat-compatibility does not apply there anyway.
- Token-priced GPT Image costs vary with the quality setting and the output tokens used. Budget per call from the AA "max" figure (about $0.21/image) as the worst case.

### Gaps
- No primary OpenAI pricing page was fetched for GPT Image 2.6; the token rates are from third parties.
- fal/Replicate per-model prices and their OpenAI-compatibility claims were not verified.
- BFL, Ideogram, Kling, MiniMax and ByteDance official API docs were not fetched.
- Stability AI's 2026 API and model status (SD 3.5 / later) was not researched.
