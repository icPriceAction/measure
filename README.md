# icPA - Measure for NinjaTrader 8

[![NinjaTrader 8](https://img.shields.io/badge/Platform-NinjaTrader%208-black.svg)](https://ninjatrader.com)
[![License: Personal Use](https://img.shields.io/badge/License-Personal%20Use-6E6E6E.svg)](#license)
[![YouTube Guide](https://img.shields.io/badge/YouTube-Watch%20Walkthrough-red.svg)](https://youtube.com/@icPriceAction)
[![Website](https://img.shields.io/badge/Website-icpriceaction.com-111213.svg)](https://icpriceaction.com)
[![Buy Me a Coffee](https://img.shields.io/badge/Support-Buy%20Me%20a%20Coffee-FFDD00?logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/icpriceaction)

A specialized Drawing Tool engineered for Price Action day trading. Select an area of the chart and it shows the price move in ticks, points and currency, together with the duration, bar count, start time and end time.

---

## 📺 Video Walkthrough & Setup

Watch the complete breakdown of parameters, price action context, and chart examples on YouTube:

[![Watch the Video](assets/preview.png)](https://youtube.com/@icPriceAction)

> **[▶ Click here to watch the full YouTube walkthrough](https://youtube.com/@icPriceAction)**

---

## ☕ Support the Project

All tools by **icPriceAction** are **100% free and open-source for personal trading use**. There are no paywalls, subscriptions, or locked features and there never will be!

Developing, optimizing for zero latency on multiple charts/instruments, and maintaining documentation and releases takes a **considerable amount of personal time and ongoing effort**.

If this tool saves you screen time, improves your execution, or cleans up your charts, buying a coffee is the best way to support continued development:

<p align="left">
  <a href="https://buymeacoffee.com/icpriceaction" target="_blank">
    <img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" width="190">
  </a>
</p>

> **[☕ Support Development on Buy Me a Coffee](https://buymeacoffee.com/icpriceaction)**

---

## ⚡ Key Features

- **Price at a glance:** The vertical arrow points the way you measured and shows ticks, points and the currency value for your number of contracts. Tick size and point value come from the chart's instrument.
- **Time at a glance:** The horizontal arrow shows the duration, number of bars, start time and end time, using the bars' own timestamps.
- **Snaps to the chart:** Height snaps to whole ticks and width snaps to bars, including on tick charts where bars are unevenly spaced in time.
- **Stays or clears itself:** Measurements stay on the chart until you delete them, or turn on **Temporary** to clear them with your next left-click.
- **PATS & Context Aligned:** Designed for Price Action principles (Mack / Thomas Wade) and disciplined futures execution.
- **Zero Chart Lag:** Native C# execution that reuses its drawing resources between frames, built with high-frequency 2000-tick ES/MES charts in mind.
- **Clean Visuals:** Soft pastel defaults, with labels placed outside the measured area so the bars stay readable.
- **Fully Customizable:** Configure contracts, colors, opacity, line width, font and which elements are shown via the native NT8 settings panel.

---

## ⚠️ Prerequisites & Data Requirements

- Works on any chart, instrument and bar type. No Tick Replay, Level 2 data or special Calculate mode needed.
- NinjaTrader 8.1 or later.
- NinjaTrader stamps each bar with its closing time, so start and end times are bar closing times.
- The currency value is gross. Commission and fees are not included.

---

## 📥 Installation Guide

1. Head to the **[Releases](https://github.com/icPriceAction/[REPO-SLUG]/releases)** tab of this repository.
2. Download the latest release `.zip` file.
   - *Note: Do NOT extract or unzip the file.*
3. Open **NinjaTrader 8**.
4. In the Control Center, navigate to:
   `Tools` ➔ `Import` ➔ `NinjaScript Add-On...`
5. Select the downloaded `.zip` file and click **Open**.
6. A success dialog will appear confirming the tool has been imported.
7. Open any chart, open the Drawing Tools menu, and select **icPA - Measure**.

### How to use it

1. Click the first corner, move the mouse, then click the second corner.
2. Drag a corner to resize. Drag an edge, an arrow or a label to move.
3. The inside of the rectangle isn't clickable, so you can still select the bars and drawings underneath.

---

## ⚙️ Parameters & Configuration

| Parameter | Group | Type | Default | Description |
| :--- | :--- | :--- | :--- | :--- |
| Contracts | 1. General | Integer (1–100000) | 1 | Number of contracts used for the currency value. |
| Temporary | 1. General | Boolean | False | Remove the measurement on the next left-click on the chart. When off, it stays until you delete it. |
| Show price label | 2. Visuals | Boolean | True | Ticks, points and currency value at the tip of the vertical arrow. |
| Show time label | 2. Visuals | Boolean | True | Duration, start time and end time next to the horizontal arrow. |
| Show bar count | 2. Visuals | Boolean | True | Adds the number of bars to the time label. |
| Show arrows | 2. Visuals | Boolean | True | Vertical and horizontal arrows through the middle of the rectangle. |
| Show edge tags | 2. Visuals | Boolean | True | Price tags at the right edge and time tags at the bottom edge of the panel. |
| Up color | 2. Visuals | Color | Pastel green (`#86CFB0`) | Used when you measure from low to high. |
| Down color | 2. Visuals | Color | Pastel coral (`#F2A08A`) | Used when you measure from high to low. |
| Label text color | 2. Visuals | Color | Dark slate (`#1F2937`) | Text color of the labels and edge tags. |
| Fill opacity (%) | 2. Visuals | Integer (0–100) | 18 | Opacity of the rectangle's fill. 0 is outline only. |
| Line width | 2. Visuals | Decimal (0.5–10) | 1.5 | Width of the rectangle's outline and the arrows, in pixels. |
| Label font | 2. Visuals | Font | Segoe UI, 12 | Font of the labels and edge tags. |

---

## 📝 Changelog

- **v1.0.0** (2026-12-23) - Initial public release. Cleaned and optimized by icPriceAction.

---

## 🐛 Bug Reports & Feature Requests

Found an issue or have an enhancement idea?
Please submit an issue on the [Issues tab](https://github.com/icPriceAction/[REPO-SLUG]/issues).

---

## License

Free for personal trading use. Commercial resale, redistribution, or repackaging is strictly prohibited. See [LICENSE](LICENSE).

---

## ⚖️ Disclaimer

Futures trading involves substantial risk of loss and is not suitable for every investor. All indicators, drawing tools, strategies, and documentation provided by **icPriceAction** are for educational and analytical purposes only. Nothing herein constitutes financial or investment advice. Automated strategies can lose money and may behave differently in live markets than in simulation or backtests.

NinjaTrader® is a registered trademark of NinjaTrader, LLC. icPriceAction is an independent developer with no official affiliation to NinjaTrader, LLC.