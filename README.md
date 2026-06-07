# 👻 GhostBoard

A lightweight, premium virtual keyboard built specifically for Windows-based handheld gaming PCs (like the **ASUS ROG Ally**, **MSI Claw**, **Lenovo Legion Go**, and **Steam Deck running Windows**). 

GhostBoard offers a superior touch typing and customization experience compared to the default Windows Touch Keyboard, featuring highly visible custom neon themes, gamepad-friendly layouts, and advanced clipboard management.

---

## 🎮 Why GhostBoard is Better than Windows Touch Keyboard for Handhelds

| Feature | 👻 GhostBoard | 🪟 Windows Touch Keyboard |
| :--- | :--- | :--- |
| **Symmetric Split Layout** | Yes (Perfect for thumb typing while holding the console) | Basic / Hard to configure |
| **Performance** | Lightweight, native WPF app. Launches and responds instantly. | Heavy, bloated Web-based container. Slow to pop up. |
| **Custom RGB Themes** | Global preset themes & full custom colors to match device lighting. | Static color accents, limited customization. |
| **Position Presets (Slots)** | Save/restore up to 3 window sizing/layout presets instantly. | Standard docking, takes up half the screen. |
| **Always-on-Top / Non-Intrusive** | Transparent overlay. Never steals active input focus. | Frequently hides active game/launcher input fields. |
| **Clipboard History (Win + V)** | Custom history with Pinning, Timestamp grouping, and Image support. | No image previews, deletes pinned items on reboot. |
| **Tactile Key Previews** | Android Gboard-style click-popups for visual feedback. | Standard button presses with no hover/pressed clarity. |

---

## 🚀 Key Features

### 1. Gamepad-Friendly & Symmetric Layouts
- **Standard 60% & TKL layouts**: Clean, compact virtual layouts tailored for touchscreens.
- **Symmetric Split Layout**: Splits the keyboard into two halves with a customizable gap width. This allows you to comfortably grip your ROG Ally/MSI Claw with both hands and type using your thumbs.
- **3-Slot State Management**: Position and size the keyboard differently for various games/launchers, and save/load these presets using Slots 1, 2, and 3.

### 2. Custom Neon Styling & Theme Engine
- **Preset Themes**: Instantly change styles with presets like *Cyber Cyan*, *Neon Pink*, *Dark Obsidian*, *Emerald Forest*, and *Solar Flare*.
- **Configurable RGB Colors**: Custom dropdown color pickers let you change the Background, Border, Keys, Key Text, and Accent colors globally to match your console's RGB accent lighting.
- **Gboard-style Key Popups**: Visual feedback showing a bubble-preview of the clicked key, automatically matching your active theme's colors.

### 3. Built-In Advanced Clipboard Manager
- **Today/Yesterday Separators**: Automatically groups clipboard entries with smart timestamp badges (e.g. *Today at 2:30 PM*).
- **Persistent Pinning**: Pin up to 5 items to save them permanently (saved in `pinned_clipboard.json` across app reboots).
- **Image Support**: Displays thumbnails for copied screenshots, and copies them back to the active clipboard instantly.
- **Centered Hover Preview**: Hovering over the eye icon (`👁`) opens a large centered preview window that stays topmost but does not steal focus.
- **Touch Swipe/Scroll**: Full touchscreen swiping/panning support in the clipboard history list.

---

## 🎹 Keyboard Shortcuts

- **`Ctrl` + `Alt` + `K`**: Toggle the keyboard's visibility instantly from anywhere (ideal for mapping to a gamepad back macro-paddle!).
- **Hold Slot 1/2/3 button**: Saves the current window size, layout, gap width, and screen position to that slot.
- **Click Slot 1/2/3 button**: Instantly restores the saved position, size, and layout.

---

## 🛠 Installation & Setup

1. **Prerequisites**: Windows 10/11 with .NET 8.0 Runtime installed.
2. **Download & Run**: Clone the repository or download the latest release and run `GhostBoard.exe`.
3. **Controller Mapping**: For the best experience on ROG Ally (Armoury Crate) or MSI Claw (Center M), map a back button/macro to trigger `Ctrl + Alt + K` to summon or hide the keyboard instantly mid-game.

---

## 💻 Tech Stack
- **Framework**: WPF (Windows Presentation Foundation) & .NET 8.0
- **APIs**: Windows Runtime (WinRT) for native Clipboard history integration & Win32 API hooks for global keyboard toggles.
