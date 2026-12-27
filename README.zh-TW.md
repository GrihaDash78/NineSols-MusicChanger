# MusicChanger — Nine Sols 音樂替換

[Русский](README.md) · [English](README.en.md) · **繁體中文**

這是一款非官方的 [Nine Sols](https://store.steampowered.com/app/1809540/Nine_Sols/)（BepInEx 5）模組，可將頭目戰配樂與其他 BGM 事件替換為音樂包中的曲目。內含 **MusicChanger** 外掛、音樂包編輯器 **PackTool** 與範例音樂包 `ExamplePack`。目前版本：**1.0.3**。

> 外掛與 PackTool 由 [DeepSeek V4.1](https://deepseek.com/) 協助開發，並經人工審閱與修正。

模組以一般 BepInEx 外掛的形式透過 Gale（或 r2modman）安裝，不會修改遊戲檔案。音樂來自音樂包——放在 `BepInEx\plugins` 底下、包含 `pack.json` 與音訊檔案的資料夾。外掛會自動找到所有音樂包，因此第三方音樂包直接放進外掛資料夾即可。音樂包是與外掛分開安裝的；其中一個例子是 [MGR: Revengeance Boss Music Pack](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MGRBossMusicPack/)（Thunderstore）。

儲存庫包含外掛原始碼（`MusicReplacer\`）與音樂包編輯器原始碼（`PackTool\`）。編譯好的版本可在 [Releases](https://github.com/GrihaDash78/NineSols-MusicChanger/releases)（外掛、自包含 PackTool 與範例音樂包）與 Thunderstore 取得：[MusicChanger](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MusicChanger/)——外掛與 `ExamplePack`（Thunderstore 套件不含 PackTool）。

## 📊 一覽

| 項目 | 數值 |
|---|---:|
| 版本 | **1.0.3** |
| `ExamplePack` 曲目數 | **1** |
| `events.txt` 參考清單中的 BGM 事件數 | **109** |
| Configuration Manager 設定數 | **9** + 每個音樂包各有一個啟用開關與優先度 |
| 設定介面與 PackTool 語言 | **3**（俄文、英文、繁體中文） |
| PackTool 介面字串數 | **127** × 3 種語言 |
| 外掛原始檔 | **11** 個 `.cs`（約 3,540 行） |
| PackTool 原始檔 | **10** 個 `.cs`（約 4,615 行） |
| 音樂包格式 | `format: 1` |
| GitHub 壓縮檔大小 v1.0.3 | **≈ 10.1 MB** |
| MusicChanger 套件大小（Thunderstore） | **≈ 2.0 MB** |

## 📑 功能

- **替換任何 BGM 事件**——只要某個已啟用的音樂包對應了該 Wwise 事件，外掛就會攔截它：頭目配樂、片尾字幕、區域音樂，或其他模組新增的自訂事件（例如 `TPoV_Replacement1`）。事件名稱區分大小寫。
- **串流播放**（`Streaming`，預設啟用）——MP3 會在背景執行緒中預先解碼，音樂幾乎立即開始且不會造成畫面掉幀。關閉後會在播放前將整首曲目解碼到記憶體。
- **平滑淡入淡出**（0–5 秒）：開始播放、離開場景、死亡與重新開始時皆適用。
- **個別曲目調整**：`gainDb`、`start` / `end` 邊界、循環模式 `whole` / `region` / `once`、`loopStart` / `loopEnd` 循環點，以及選用的獨立人聲軌。
- **同時使用多個音樂包**——每個音樂包在「音樂包」分類中都有**啟用**開關與**優先度**。若多個音樂包對應同一事件，優先度較高者勝出；變更會在下一個 BGM 事件生效，無需重新啟動遊戲。
- **遊戲音量與暫停**——替換音樂會跟隨遊戲的主音量與 BGM 音量滑桿，並在暫停選單開啟時降低 10 dB，與遊戲原生音樂一致。
- **設定介面多語系**——俄文、英文、繁體中文（依遊戲或系統語言自動判斷）。
- 支援的音訊格式：`.mp3` 與 `.wav`。

## 📥 安裝

### 需求

- 正版 **Nine Sols**（Windows、Steam）。
- **BepInEx 5**——在 Gale / r2modman 中以 `BepInEx-BepInExPack` 套件安裝（Nine Sols 社群使用 `5.4.2100`）。
- **Gale** 或 **r2modman**（建議），或手動安裝到 BepInEx。
- **BepInEx Configuration Manager**（選用）——在遊戲中按 F1 調整設定與音樂包。
- PackTool **不需要**安裝 .NET：GitHub 版本是單一自包含 `PackTool.exe`（單檔、免執行階段）。Thunderstore 套件不含 PackTool；模組本身不需要 .NET。

模組不含遊戲執行檔，也不會修改遊戲檔案。

### 透過 Gale 安裝（Thunderstore）

1. 開啟 [MusicChanger](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MusicChanger/)，透過 Gale / r2modman 安裝套件。
2. 透過 Gale 啟動遊戲。
3. 依需求安裝任何 Thunderstore 音樂包——例如 [MGR: Revengeance Boss Music Pack](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MGRBossMusicPack/)（它相依於 MusicChanger，會自動一併安裝）。

### 手動安裝（GitHub Releases）

1. 從 [Releases](https://github.com/GrihaDash78/NineSols-MusicChanger/releases) 下載 `GrihaDash78-MusicChanger-1.0.3.zip`。
2. 關閉遊戲，將壓縮檔中的 `GrihaDash78-MusicChanger` 資料夾解壓縮到 `BepInEx\plugins\`。在 Gale 設定檔中這是 `%APPDATA%\com.kesomannen.gale\nine-sols\profiles\<設定檔>\BepInEx\plugins\`。解壓後應為 `BepInEx\plugins\GrihaDash78-MusicChanger\NineSolsMusicReplacer.dll`。
3. 啟動遊戲。

獨立的音樂包不包含在 GitHub 版本中——請從 Thunderstore 安裝，或自行製作（見下方）。

### 自製音樂包與 PackTool

音樂包是一個包含 `pack.json` 與 `.mp3` / `.wav` 音訊檔的資料夾，放在 `BepInEx\plugins` 的任一子資料夾（外掛會遞迴尋找 `pack.json`）。音訊檔請放在 **`pack.json` 旁邊**（不要用 `audio\` 子資料夾）：Gale 與 r2modman 會把外掛資料夾內未知的目錄攤平，因此音訊放在子資料夾的音樂包在透過模組管理工具安裝後可能找不到檔案。`ExamplePack` 已作為最小可用範例內建。

1. 執行 GitHub 版本模組資料夾中的 `PackTool\PackTool.exe`（或單獨的 `PackTool-1.0.3-win-x64.exe`），或將音樂包資料夾／檔案路徑作為第一個參數傳入。
2. 按「開啟資料夾...」並選擇 `BepInEx\plugins`（或任何含音樂包的資料夾）——編輯器會找到所有 `pack.json`。
3. 選擇音樂包與項目，編輯事件、標題、音訊檔、音量、邊界與循環。插入按鈕會採用目前的預覽位置；波形可用滑鼠滾輪縮放，拖曳可跳轉位置。
4. 用「播放」、「停止」與「檢查循環」確認聽感，然後按「儲存」——`pack.json` 會寫回音訊檔旁。新增項目或選擇其他音訊檔時，PackTool 會把檔案複製到 `pack.json` 所在的音樂包資料夾，並只寫入檔名。

事件參考清單為 `ExamplePack\events.txt`：12 個主要事件（頭目與片尾字幕）附說明，以及 97 個其他 BGM 事件。PackTool 也接受手動輸入的任何其他事件名稱。

最小 `pack.json`：

```json
{
  "format": 1,
  "id": "MyPack",
  "name": "My Music Pack",
  "version": "1.0.0",
  "tracks": [
    {
      "event": "BGM_A2_S5_SpearHorse",
      "title": "My Track",
      "instrumental": "track.mp3",
      "vocals": "",
      "gainDb": -6.0,
      "start": 0.0,
      "end": 0.0,
      "loop": "region",
      "loopStart": 12.5,
      "loopEnd": 95.0
    }
  ]
}
```

- `event`——Wwise 事件名稱；
- `instrumental` / `vocals`——`.mp3` / `.wav` 的檔名（或相對於 `pack.json` 所在資料夾的路徑）；檔案請放在 `pack.json` 旁邊；
- `gainDb`——音量偏移（dB）；
- `start` / `end`——片段邊界（秒，`end = 0` 表示到檔案結尾）；
- `loop`——`whole`（循環 `start`..`end`）、`region`（循環 `loopStart`..`loopEnd`）或 `once`（只播放一次）；
- `vocals`——選用的獨立人聲軌（由「人聲軌」設定開關）。

## ⚙️ 設定

設定儲存在 `BepInEx\config\NineSolsMusicReplacer.cfg`，可在遊戲中透過 **BepInEx Configuration Manager**（F1）編輯。分類與選項已本地化；進階選項需在 Configuration Manager 中開啟進階設定才會顯示。

| 分類 | 設定 | 預設值 | 說明 |
|---|---|---|---|
| 一般 | 啟用 | 啟用 | 音樂替換總開關。關閉時播放遊戲原始音樂。 |
| 一般 | 串流模式 | 啟用 | 在背景下需求解碼 MP3（音樂幾乎立即開始、記憶體用量較低）。關閉——先將整首曲目解碼到記憶體。 |
| 一般 | 音量 | 0.8 | 替換曲目的音量（0..1）。 |
| 一般 | 淡入（秒） | 0.4 | 替換曲目開始時的淡入時間。 |
| 一般 | 淡出（秒） | 1.5 | 替換曲目停止時的淡出時間。 |
| 一般（進階） | 人聲軌 | 啟用 | 若音樂包提供獨立人聲軌則播放；立即生效。 |
| 音樂包 | 啟用音樂包「<名稱>」 | 啟用 | 個別音樂包開關；從下一個 BGM 事件生效。 |
| 音樂包 | 音樂包「<名稱>」的優先度 | `ExamplePack` 為 0，其他為 1 | 多個音樂包對應同一事件時數值較高者勝出；相同時清單中較下方者勝出。 |
| 除錯（進階） | 跟隨遊戲音量 | 啟用 | 依遊戲主音量與 BGM 滑桿縮放替換音樂。 |
| 除錯（進階） | 隨遊戲暫停 | 啟用 | 暫停選單開啟時將替換音樂降低 10 dB。 |
| 除錯（進階） | 事件日誌 | 啟用 | 將與 BGM 相關的音訊事件寫入 BepInEx 日誌（方便尋找事件名稱）。 |

模組在 `BepInEx\LogOutput.log` 中的訊息來源為 `MusicChanger`（`[Info   :MusicChanger]`），觀察器診斷訊息則標記為 `[Obs]`。PackTool 的設定另外儲存在 `%APPDATA%\NineSolsPackTool\settings.json`。

## 🗑 解除安裝

1. 關閉遊戲。
2. 在 Gale / r2modman 中移除 MusicChanger 套件（以及你安裝的音樂包）。手動安裝者請刪除 `BepInEx\plugins\GrihaDash78-MusicChanger` 資料夾（若有另外安裝音樂包，也一併刪除其資料夾）。
3. 可視需要刪除 `BepInEx\config\NineSolsMusicReplacer.cfg` 與 `%APPDATA%\NineSolsPackTool` 資料夾。

存檔與遊戲設定不會受到影響。

## ⚠️ 注意事項

- 安裝、移除或編輯音樂包前請先關閉遊戲。
- 模組不會修改遊戲檔案，遊戲更新不會使其失效。
- 新增、修改或刪除 `pack.json` 與音訊檔會在下次啟動遊戲時生效。啟用與優先度開關則從下一個 BGM 事件起即時生效。
- 音樂包的音訊檔請放在 `pack.json` 旁邊：Gale / r2modman 會攤平 `BepInEx\plugins` 下未知的目錄，因此 `audio\` 之類的子資料夾在透過模組管理工具安裝後不會保留。
- 正在播放的曲目不會因音樂包設定變更而中斷，會播放到下一個事件。
- 各曲目音量差異很大：自製音樂包請用 PackTool 調整 `gainDb`。
- 遊戲音訊使用 Wwise；來自第三方音庫的事件（例如其他模組的自訂事件）只有在音樂包中明確列出事件名稱時才會被攔截。
- MIT 授權僅涵蓋外掛與 PackTool 的程式碼，不涵蓋音樂或其他第三方素材。

## 📝 1.0.3 更新內容

- 音樂包改為將音訊檔放在 `pack.json` 旁邊（攤平配置，不用 `audio\` 子資料夾）：Gale / r2modman 會攤平外掛內的未知目錄，因此透過模組管理工具安裝的音樂包能正確找到檔案；
- PackTool 新增或替換音訊檔時會複製到 `pack.json` 所在的音樂包資料夾，並只寫入檔名；提示與取代對話框已同步更新；
- 若舊音樂包仍參照 `audio\track.mp3`，外掛也會在音樂包資料夾中依檔名尋找曲目；攤平到外掛資料夾的內建 `ExamplePack` 也會被視為內建（優先度 0）；
- Thunderstore 套件不再包含 PackTool 與 `LICENSE`：音樂包編輯器改隨 GitHub 版本提供（`PackTool-1.0.3-win-x64.exe` 與版本壓縮檔中的 `PackTool\PackTool.exe`，自包含單一檔案，免安裝 .NET）；
- `ExamplePack`、README 與更新紀錄已配合攤平配置更新。

## 📝 1.0.0 更新內容

- 首個公開發行版本：MusicChanger 1.0.0 外掛與 PackTool 1.0.0；
- 替換音樂包中對應的任何 BGM 事件；串流模式（背景下解碼 MP3）與傳統完整解碼模式；
- 開始、離開場景、死亡與重新開始時的平滑淡入淡出；暫停時降低音量；跟隨遊戲音量；人聲軌；
- 「音樂包」分類中的啟用開關與優先度，即時生效；
- 本地化設定介面（俄文、英文、繁體中文）；布林設定為「啟用 / 停用」按鈕；
- PackTool：含波形、縮放、試聽、循環檢查、音量滑桿與音量提示（LUFS）的音樂包編輯器；介面支援三種語言；
- `ExamplePack`：免版稅曲目「Шторм над поднебесной」（循環 `region` 14.118..74.714 秒，`gainDb -4.0`），`events.txt` 參考清單擴充至 109 個事件；
- MIT 授權程式碼與音樂權利聲明；
- 俄文、英文與繁體中文 README。

## 🐛 已知問題

- 僅支援 `.mp3` 與 `.wav`；其他格式會略過並在日誌中顯示警告。
- 新增、修改或移除音樂包與音訊檔需重新啟動遊戲。
- 人聲軌是預留功能：`ExamplePack` 沒有獨立人聲軌，播放的是完整混音。
- PackTool 是 Windows（WinForms）程式；GitHub 版本為自包含單一檔案，不需要安裝 .NET。

## 📦 壓縮檔內容

GitHub Releases，`GrihaDash78-MusicChanger-1.0.3.zip`：

```text
GrihaDash78-MusicChanger\           模組資料夾（解壓縮到 BepInEx\plugins\）
  NineSolsMusicReplacer.dll         MusicChanger 1.0.3 外掛
  NAudio.dll                        NAudio 1.9.0 音訊函式庫
  NLayer.dll                        NLayer 3.1.1 MP3 解碼器
  ExamplePack\                      內建範例音樂包（優先度 0）
    pack.json
    events.txt                      109 個 BGM 事件參考清單
    shtorm-nad-podnebesnoy-4-cd4c02_trimmed.mp3
  PackTool\PackTool.exe             音樂包編輯器，自包含單一檔案（免 .NET，23.6 MB）
  manifest.json, icon.png, README.md, README.en.md, README.zh-TW.md, CHANGELOG.md, LICENSE
```

`PackTool-1.0.3-win-x64.exe` 另外附在 Release 中——同樣的音樂包編輯器，給只需要 PackTool 的使用者。

Thunderstore 套件：

```text
GrihaDash78-MusicChanger-1.0.3.zip        ≈ 2.1 MB
  manifest.json, icon.png, README.md, CHANGELOG.md
  NineSolsMusicReplacer.dll, NAudio.dll, NLayer.dll
  ExamplePack\                            pack.json, events.txt, *.mp3（與 pack.json 同層）
```

Thunderstore 套件不含 PackTool 與 `LICENSE`；模組管理工具會把 `ExamplePack` 攤平到外掛資料夾，外掛仍會在那裡找到它的 `pack.json` 與音訊檔。

### 儲存庫結構

```text
MusicReplacer\                      外掛原始碼（C#、netstandard2.1、BepInEx 5）
PackTool\                           音樂包編輯器原始碼（C#、WinForms、.NET 9）
LICENSE                             MIT 授權（僅程式碼）
README.md                           說明文件（俄文）
README.en.md                        說明文件（英文）
README.zh-TW.md                     說明文件（繁體中文）
```

從原始碼編譯（需要 .NET SDK 9，以及含 `Assembly-CSharp.dll` 與 `Newtonsoft.Json.dll` 的遊戲資料夾）：

```powershell
dotnet build MusicReplacer\NineSolsMusicReplacer.csproj -c Release -p:NineSolsPath="G:\SteamLibrary\steamapps\common\Nine Sols"
dotnet build PackTool\PackTool.csproj -c Release
```

音訊檔（`*.mp3`、`*.ogg`、`*.wav`）不會提交到儲存庫——只隨發行壓縮檔與 Thunderstore 套件提供。

## 🙏 致謝

- **Red Candle Games**——Nine Sols。
- **BepInEx** 與 **Harmony**——外掛載入與修補。
- **NAudio** 與 **NLayer**——MP3 與 WAV 解碼。
- **BepInEx Configuration Manager**——遊戲內設定。
- **Zvukogram.com / Suno**——`ExamplePack` 使用的免版稅曲目「Шторм над поднебесной」。
- **Gale** 與 **r2modman**——模組管理工具。
- [DeepSeek V4.1](https://deepseek.com/)——外掛與 PackTool 的開發協助。

## 📄 免責聲明

這是一款非官方的粉絲自製模組，與 Red Candle Games 無關，亦未獲其認可。Nine Sols 及相關素材版權屬於 Red Candle Games；由獨立音樂包散布的音樂與其他第三方素材，其權利屬於各自的所有者。外掛與 PackTool 的原始碼依 MIT 授權釋出（見 `LICENSE`）；此授權不涵蓋音樂或其他第三方素材。本模組不含 Nine Sols 的執行檔，也不會修改它們。使用風險請自行承擔。
