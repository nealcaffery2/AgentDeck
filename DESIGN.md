# AgentDeck workspace design

The workspace is a native Windows tool for completing tasks with senior agents and local workers. Refine the existing interface; preserve its charcoal, graphite and mint identity. The user's December 1, 2026 brief explicitly keeps the colors.

## Palette

Use the existing application resources: Canvas `#141719`, Panel `#1B2022`, Control `#272E31`, Line `#384145`, Text `#E7EFEC`, Muted `#A6B5B1`, Mint `#91E6BC`. These seven values are covered by the workspace smoke checks. Mint identifies the primary action, selected menu text, and keyboard focus. Secondary actions recede through transparent surfaces rather than new colors.

## Hierarchy and layout

Keep the three resizable, collapsible areas: project navigation and agent availability, conversation and composer, execution and usage. Project names take precedence over their profiles. Use Segoe UI with 24–26 DIP workspace headings, 14–16 DIP section headings, and 12–14 DIP supporting text. Use spacing and weight to establish hierarchy rather than additional panels or decorative animation.

The empty conversation explains how to start and disappears when saved or new messages render. The task composer retains permission mode, local delegation, attachments, cancellation Enter to send (Shift+Enter for a new line), and file drops anywhere in the window. Execution status takes precedence over usage details.

## Native controls

Shared button and checkbox templates preserve the actual WPF controls and their automation peers. A noneditable ComboBox template is scoped to the permission picker; it preserves `PART_Popup`, the parent control's keyboard handling, and the selected-item binding. Do not apply that template to editable ComboBoxes. Draw the small workspace symbols as vector paths.

The app currently targets .NET 8 WPF. Do not add .NET 9 `ThemeMode`, introduce a UI framework dependency, or migrate the runtime as part of visual polish. A later runtime migration is separate work.

## Verification

Build and run `tests/AgentDeck.Smoke`. Workspace checks use disposable data, verify the palette, measure the 960 and 1320 DIP layouts, check required template parts and focusability, and confirm existing conversations are visible without the empty state. Native UI inspection additionally covers rendered styling and permission selection. Full screen-reader and Windows High Contrast testing remain separate verification work; focusability checks alone do not prove either.
