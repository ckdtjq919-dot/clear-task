# ClearTask Visual Design System (`Operate` Mode)

## 1. Visual World & Anti-Slop Commitments
ClearTask is a **Windows 11 native process workbench** for non-technical users. Following `impeccable` Operate-mode principles:
- **Zero emoji-as-icons**: Every icon uses consistent-weight monochrome vector `Geometry` definitions in `Themes/Icons.xaml`.
- **Zero nested cards / zero 3-card hero grids**: The window uses an edge-to-edge 3-plane architectural layout separated by crisp 1px hairlines (`NavigationRail` | `ProcessWorkspace` | `ProcessDetailPanel`).
- **Zero one-sided selection stripes**: Selected rows use a calm full-row tonal wash (`RowSelectedBrush`), never a 3px left bar.
- **Native Windows 11 DWM integration**: Window titlebars dynamically sync with Light/Dark mode via `DwmSetWindowAttribute(DWMWA_USE_IMMERSIVE_DARK_MODE)`.
- **Signature Move**: A razor-thin live 30-sample CPU telemetry ribbon integrated directly into the left rail alongside compact 1-click Top-3 consumers, paired with a sticky bottom action bar in the Inspector.

## 2. Color Palettes (WCAG 2.2 AA >= 4.5:1 verified)
- **Light ("Warm Technical Stone & Precision Teal")**:
  - Rail `#ECEAE4` · Canvas `#FAF9F6` · Table `#FFFFFF` · Inspector `#F4F2ED` · Divider `#DFDDD6`
  - Primary Ink `#18181B` · Secondary `#4A4A52` · Muted `#5C5C66`
  - Precision Teal Accent `#0F6B66` · Soft `#DFF0ED` · Accent Ink `#0C5955`
- **Dark ("Anodized Obsidian & Mineral Teal")**:
  - Rail `#111315` · Canvas/Table `#16191D` · Inspector `#1A1E23` · Divider `#262C34`
  - Primary Ink `#F1F3F5` · Secondary `#B6BFC9` · Muted `#8F99A5`
  - Mineral Teal Accent `#0E746C` · Soft `#132B2A` · Accent Ink `#5EEAD4`
- **4-Level Safety Semantics** (always paired with distinct vector icon shapes + Korean text labels, never color alone):
  - `Safe` (Emerald check-circle) · `Caution` (Amber triangle) · `Discouraged` (Rust stop-diamond) · `Forbidden` (Crimson shield-lock) · `Unknown` (Neutral ring)

## 3. Typography & Rhythm
- Font family: `Segoe UI Variable Text, Malgun Gothic, Segoe UI`
- Tabular numerals (`Typography.NumeralAlignment="Tabular"`) on all CPU, RAM, I/O, PID, and count readouts.
- 4-unit spacing scale (`4 / 8 / 12 / 16 / 20`).
