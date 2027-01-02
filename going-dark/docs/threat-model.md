# What this session protects

The guest processes local questions without a network adapter. Neither a model provider nor a network observer receives a request from the offline model. Downloads happen during installation. The Windows desktop and other running apps keep their normal connectivity.

## Trust boundaries

* Trust the local person, hardware, host, WSL, QEMU, boot files and guest kernel. The guest cannot establish the integrity of its host. A compromised Windows or WSL host can observe input, screen, serial messages, memory, keys and output or substitute a guest. Never use this on a device suspected of compromise.
* Treat input, inference and output as untrusted data. The guest accepts one bounded question at a time. No tools, URL handlers, shell, browser, plugins, agent handoff, storage API or network providers exist in the protocol. Responses render as plain text. A hypervisor escape remains possible.
* The VM has two read-only images, volatile working storage, no shared directories or clipboard device and no guest swap. The service runs under a dynamic account with no capabilities. It refuses to start inference on failed checks. A separate verification query exercises the model before user input.
* There is no persona, credential, wallet, encrypted vault or API client in the VM. No user keys are requested or rotated. The normal AgentDeck and Venice sessions are separate applications with independent data handling. No information flows to them through the launcher.
* Closing disconnects the pipe. The supervisor terminates the guest, with a one-hour maximum lifetime. This does not guarantee secure erasure. Host paging, hibernation, input methods, clipboard history, logs, crash dumps, backups, screen capture or hardware may retain data. The app neither reads nor clears the host clipboard automatically. Host processes and security monitoring remain visible.
* No anonymity, protection from a malicious administrator, host-wide egress enforcement or physical-device forensics protection is asserted. Use a trusted patched host. Limit what you enter.

The adapter test adds a disconnected network device. The socket test deliberately supplies a permissive socket implementation. Neither test contacts a remote endpoint. These tests check specific controls and do not prove the absence of every possible leak.
