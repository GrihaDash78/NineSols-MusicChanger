# MusicChanger — замена музыки в Nine Sols

Неофициальный мод для [Nine Sols](https://store.steampowered.com/app/1809540/Nine_Sols/) (BepInEx 5), который заменяет темы боссов и другие BGM-события игры на треки из музыкальных паков. В комплекте — плагин **MusicChanger**, редактор паков **PackTool** и пример пака. Актуальная версия — **1.0.0**.

> Плагин и PackTool написаны с помощью [DeepSeek V4.1](https://deepseek.com/) и последующих ручных исправлений.

Мод ставится как обычный плагин BepInEx через Gale (или r2modman) и не изменяет файлы игры. Музыка берётся из паков — папок с `pack.json` и аудиофайлами, лежащих внутри `BepInEx\plugins`. Плагин сам находит все паки, поэтому чужие паки можно просто класть в папку плагинов.

В репозитории лежат исходники плагина (`MusicReplacer\`) и редактора паков (`PackTool\`). Готовые сборки — в [Releases](https://github.com/GrihaDash78/NineSols-MusicChanger/releases) и на Thunderstore:

- [MusicChanger](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MusicChanger/) — плагин, `ExamplePack` и лёгкий PackTool;
- [MGR: Revengeance Boss Music Pack](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MGRBossMusicPack/) — пак с музыкой Metal Gear Rising: Revengeance (только Thunderstore).

## 📊 В цифрах

| Что | Сколько |
|---|---:|
| Версия | **1.0.0** |
| Треков в MGR-паке | **12** (10 аудиофайлов) |
| BGM-событий в справочнике `events.txt` | **109** |
| Настроек в Configuration Manager | **9** + переключатель и приоритет у каждого пака |
| Языков интерфейса настроек и PackTool | **3** (русский, английский, Traditional Chinese) |
| Строк интерфейса PackTool | **127** × 3 языка |
| Исходников плагина | **11** файлов `.cs` (~3 540 строк) |
| Исходников PackTool | **10** файлов `.cs` (~4 615 строк) |
| Формат пака | `format: 1` |
| Размер архива GitHub v1.0.0 | **≈ 19,6 МБ** |
| Размер пака MusicChanger (Thunderstore) | **≈ 2,4 МБ** |
| Размер MGR-пака (Thunderstore) | **≈ 59,6 МБ** |

## 📑 Что умеет

- **Замена любых BGM-событий** — плагин перехватывает событие Wwise, если оно описано в любом включённом паке: темы боссов, титры, музыка локаций, кастомные события других модов (например, `TPoV_Replacement1`). Имена событий чувствительны к регистру.
- **Потоковый режим** (`Streaming`, включён по умолчанию) — MP3 декодируется в фоновом потоке с опережением на несколько секунд: музыка стартует почти сразу и не вызывает просадок кадра. Можно выключить и декодировать весь трек в память до начала воспроизведения.
- **Плавные появление и затухание** (0–5 с) при запуске трека, выходе из сцены, смерти и рестарте.
- **Настройка каждого трека в паке**: `gainDb`, границы `start` / `end`, режим цикла `whole` / `region` / `once`, точки `loopStart` / `loopEnd` и отдельная вокальная дорожка.
- **Несколько паков одновременно** — у каждого пака в разделе «Музыкальные паки» есть переключатель и приоритет. Если паки задают одно событие, побеждает пак с большим приоритетом; изменения применяются со следующего события BGM без перезапуска игры.
- **Громкость игры и пауза** — заменяющая музыка следует ползункам общей громкости и BGM в настройках игры и приглушается на 10 дБ при открытии меню паузы, как собственная музыка игры.
- **Локализация настроек** — русский, английский и Traditional Chinese; язык определяется по языку игры или системе.
- Поддерживаемые форматы аудио: `.mp3` и `.wav`.

### Что заменяет MGR: Revengeance Boss Music Pack

Пак `MGRBossPack` v1.0.0 (распространяется только на Thunderstore, отдельным пакетом):

| Событие | Босс / момент | Трек |
|---|---|---|
| `BGM_A2_S5_SpearHorse` | Генерал Инчжао | Rules of Nature (Platinum Mix) |
| `BGM_A3_Boss` | Гоуман | I'm My Own Master Now (Platinum Mix) |
| `BGM_A4_Boss` | Яньлао | Collective Consciousness (Manic Agenda Mix) |
| `BGM_A5_Boss` | Цзецюань | The Only Thing I Know For Real (Manic Agenda Mix) |
| `BGM_A7_Boss` | Леди Эфириал | A Stranger I Remain (Manic Agenda Mix) |
| `BGM_A9_Boss` | Фуси / Нюйва | Red Sun (Maniac Agenda Mix) |
| `BGM_Boss_A10` | Цзи | The Stains of Time (Maniac Agenda Mix) |
| `BGM_Boss_A11_P1` | Эйгун, 1-я фаза | Might Makes Right |
| `BGM_Boss_A11_P2` | Эйгун, 2-я фаза (в EigongPrime — 3-я) | It Has To Be This Way (Platinum Mix) |
| `BGM_Boss_A11_P3` | Эйгун, 3-я фаза | It Has To Be This Way (Platinum Mix) |
| `BGM_Boss_A11_End` | Эйгун, финальный фрагмент | It Has To Be This Way (Platinum Mix) - Ending |
| `BGM_EndCredit_NineSols` | Титры | The War Still Rages Within |

`BGM_Boss_A11_P2` в оригинальной битве с Эйгун не используется: его включает EigongPrime в 3-й фазе (тогда в 3-й фазе звучит вариант с gain −8 дБ). `BGM_Boss_A11_End` начинается с 160,02 с трека и играет один раз; титры тоже играют один раз. Громкость каждого трека подобрана через `gainDb`, точки цикла — через `region`.

## 📥 Установка

### Требования

- Лицензионная **Nine Sols** (Windows, Steam).
- **BepInEx 5** — в Gale / r2modman ставится пакетом `BepInEx-BepInExPack` (сообщество Nine Sols использует `5.4.2100`).
- **Gale** или **r2modman** (рекомендуется) либо ручная установка в BepInEx.
- **BepInEx Configuration Manager** (опционально) — настройка параметров и паков прямо в игре по F1.
- Для PackTool **не нужен** установленный .NET: в GitHub-релизе это один `PackTool.exe` (single-file, без рантайма). В лёгкой версии для Thunderstore PackTool требует **.NET 9 Desktop Runtime**; самому моду он не нужен.

Мод не содержит исполняемых файлов игры и не изменяет файлы игры.

### Порядок установки через Gale (Thunderstore)

1. Откройте [MusicChanger](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MusicChanger/) и установите пакет через Gale / r2modman.
2. Для музыки Metal Gear Rising установите [MGR: Revengeance Boss Music Pack](https://thunderstore.io/c/nine-sols/p/GrihaDash78/MGRBossMusicPack/) — он зависит от MusicChanger и подтянет его сам.
3. Запустите игру через Gale.

### Установка вручную (GitHub Releases)

1. Скачайте `GrihaDash78-MusicChanger-1.0.0.zip` из [Releases](https://github.com/GrihaDash78/NineSols-MusicChanger/releases).
2. Закройте игру и распакуйте папку `GrihaDash78-MusicChanger` из архива в `BepInEx\plugins\`. В профиле Gale это `%APPDATA%\com.kesomannen.gale\nine-sols\profiles\<профиль>\BepInEx\plugins\`. Должно получиться `BepInEx\plugins\GrihaDash78-MusicChanger\NineSolsMusicReplacer.dll`.
3. Запустите игру.

MGR-пак в GitHub-релизы не входит (музыка принадлежит Konami / PlatinumGames); его можно поставить только с Thunderstore или собрать свой пак.

### Свои паки и PackTool

Пак — это папка с `pack.json` и аудиофайлами `.mp3` / `.wav`, положенная в любую подпапку `BepInEx\plugins` (плагин находит `pack.json` рекурсивно). В комплекте уже есть `ExamplePack` — минимальный рабочий пример.

1. Запустите `PackTool\PackTool.exe` из папки мода (в Thunderstore-версии — `BepInEx\plugins\GrihaDash78-MusicChanger\PackTool\PackTool.exe`) или передайте путь к папке/паку первым аргументом.
2. Нажмите «Открыть папку...» и укажите `BepInEx\plugins` (или иную папку с паками) — редактор найдёт все `pack.json`.
3. Выберите пак и запись, отредактируйте событие, название, аудиофайл, громкость, границы и цикл. Кнопки-вставки берут текущую позицию превью; волновую дорожку можно масштабировать колесом мыши и перетаскивать для перемотки.
4. Проверьте звучание кнопками «Играть», «Стоп» и «Проверить переход» и нажмите «Сохранить» — `pack.json` перезаписывается рядом с аудио.

Справочник событий — `ExamplePack\events.txt`: 12 основных событий (боссы и титры) с описаниями и 97 прочих BGM-событий игры. В PackTool можно ввести и любое другое имя события вручную.

Минимальный `pack.json`:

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
      "instrumental": "audio/track.mp3",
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

- `event` — имя события Wwise;
- `instrumental` / `vocals` — пути относительно папки с `pack.json` (`.mp3` или `.wav`);
- `gainDb` — смещение громкости в дБ;
- `start` / `end` — границы отрезка в секундах (`end = 0` — до конца файла);
- `loop` — `whole` (цикл `start`..`end`), `region` (цикл `loopStart`..`loopEnd`) или `once` (играть один раз);
- `vocals` — отдельная вокальная дорожка (включается настройкой «Вокальный слой»).

## ⚙️ Настройки

Настройки хранятся в `BepInEx\config\NineSolsMusicReplacer.cfg` и редактируются в игре через **BepInEx Configuration Manager** (F1). Категории и параметры переведены; расширенные параметры видны, если в Configuration Manager включён показ advanced-настроек.

| Категория | Настройка | По умолчанию | Описание |
|---|---|---|---|
| Главное | Включено | Включено | Главный переключатель замены музыки. Если выключено, играет оригинальная музыка игры. |
| Главное | Потоковый режим | Включено | Декодировать MP3 по требованию в фоновом потоке (музыка начинается почти сразу, меньше памяти). Выключено — весь трек декодируется в память до старта. |
| Главное | Громкость | 0.8 | Громкость заменяющих треков (0..1). |
| Главное | Появление, с | 0.4 | Длительность плавного появления трека. |
| Главное | Затухание, с | 1.5 | Длительность плавного затухания при остановке. |
| Главное (расширенные) | Вокальный слой | Включено | Проигрывать отдельную вокальную дорожку, если пак её предоставляет. Действует сразу. |
| Музыкальные паки | Включить музыкальный пак «…» | Включено | Переключатель пака; вступает в силу со следующего события BGM. |
| Музыкальные паки | Приоритет пака «…» | 0 у `ExamplePack`, 1 у остальных | Больше — выше приоритет при конфликте событий; при равном приоритете побеждает пак, расположенный ниже в списке. |
| Отладка (расширенные) | Громкость игры | Включено | Масштабировать заменяющую музыку по ползункам общей громкости и BGM. |
| Отладка (расширенные) | Пауза с игрой | Включено | Приглушать заменяющую музыку на 10 дБ при открытии меню паузы. |
| Отладка (расширенные) | Журнал событий | Включено | Писать в лог BepInEx события аудио, связанные с BGM (удобно для поиска имён событий). |

Строки мода в `BepInEx\LogOutput.log` начинаются с `[MGR]`. Настройки PackTool хранятся отдельно в `%APPDATA%\NineSolsPackTool\settings.json`.

## 🗑 Удаление

1. Закройте игру.
2. В Gale / r2modman удалите пакеты MusicChanger и MGR: Revengeance Boss Music Pack. При ручной установке удалите папки `BepInEx\plugins\GrihaDash78-MusicChanger` и `BepInEx\plugins\GrihaDash78-MGRBossMusicPack`.
3. При желании удалите `BepInEx\config\NineSolsMusicReplacer.cfg` и папку `%APPDATA%\NineSolsPackTool`.

Сохранения и настройки игры не затрагиваются.

## ⚠️ Важно

- Закройте игру перед установкой, удалением или правкой паков.
- Мод не изменяет файлы игры; обновления игры его не ломают.
- Новые, изменённые и удалённые `pack.json` и аудиофайлы подхватываются при следующем запуске игры. Переключатели «Включено» и «Приоритет» применяются на лету со следующего события BGM.
- Уже играющий трек при смене настроек пака не прерывается и доигрывает до смены события.
- Громкость треков сильно различается: для своих паков подбирайте `gainDb` в PackTool (в MGR-паке громкость уже подобрана).
- Аудио в игре — Wwise; события из чужих банков (например, кастомные события других модов) перехватываются, только если имя события явно указано в паке.
- Лицензия MIT относится только к коду плагина и PackTool и не распространяется на музыку и материалы третьих лиц.

## 📝 Изменения в версии 1.0.0

- первый публичный релиз: плагин MusicChanger 1.0.0, PackTool 1.0.0 и MGR: Revengeance Boss Music Pack 1.0.0;
- замена любых BGM-событий, заданных в паках; потоковый режим с фоновым декодированием MP3 и классический режим с полным декодированием;
- плавные появление и затухание при старте, выходе из сцены, смерти и рестарте; приглушение на паузе; следование громкости игры; вокальный слой;
- паки с переключателем и приоритетом в разделе «Музыкальные паки», применение на лету;
- локализованные настройки (русский, английский, Traditional Chinese); для булевых настроек — кнопки «Включено / Отключено»;
- PackTool: редактор паков с волновой дорожкой, зумом, превью, проверкой перехода, ползунком громкости и подсказкой по громкости (LUFS); интерфейс на трёх языках;
- в MGR-паке 12 треков: убрана тестовая запись `BGM_Area_A9_Party`, громкость титров `BGM_EndCredit_NineSols` — −5,0 дБ;
- в `ExamplePack` — royalty-free трек «Шторм над поднебесной» (цикл `region` 14,118..74,714 с, `gainDb -4.0`), справочник `events.txt` расширен до 109 событий;
- код под лицензией MIT, добавлены дисклеймеры по правам на музыку.

## 🐛 Известные проблемы

- Поддерживаются только `.mp3` и `.wav`; файлы других форматов пропускаются с предупреждением в логе.
- Добавление, изменение или удаление паков и аудиофайлов требует перезапуска игры.
- Вокальный слой — задел на будущее: в MGR-паке отдельной вокальной дорожки нет, играет полный микс.
- PackTool из Thunderstore-версии требует установленный .NET 9 Desktop Runtime; в GitHub-релизе PackTool собран как self-contained single-file и в установленном .NET не нуждается.
- MGR-пак не входит в GitHub-релизы из-за прав на музыку — он доступен только на Thunderstore.
- Возможны отдельные неточности в подборе громкости и точек цикла для треков MGR-пака — их можно поправить в PackTool.

## 📦 Состав архива

GitHub Releases, `GrihaDash78-MusicChanger-1.0.0.zip`:

```text
GrihaDash78-MusicChanger\           папка мода (распаковать в BepInEx\plugins\)
  NineSolsMusicReplacer.dll         плагин MusicChanger 1.0.0
  NAudio.dll                        аудио-библиотека NAudio 1.9.0
  NLayer.dll                        MP3-декодер NLayer 3.1.1
  ExamplePack\                      встроенный пак-пример (приоритет 0)
    pack.json
    events.txt                      справочник 109 BGM-событий
    audio\shtorm-nad-podnebesnoy-4-cd4c02_trimmed.mp3
  PackTool\PackTool.exe             редактор паков, self-contained single-file (без .NET, 22,7 МБ)
  manifest.json, icon.png, README.md, CHANGELOG.md, LICENSE
```

Отдельным файлом в релизе лежит `PackTool-1.0.0-win-x64.exe` — тот же редактор паков для тех, кому нужен только PackTool.

Пакеты Thunderstore:

```text
GrihaDash78-MusicChanger-1.0.0.zip        ≈ 2,4 МБ
  manifest.json, icon.png, README.md, CHANGELOG.md, LICENSE
  NineSolsMusicReplacer.dll, NAudio.dll, NLayer.dll
  ExamplePack\                            pack.json, events.txt, audio\...
  PackTool\                               лёгкая сборка: PackTool.exe + PackTool.dll + .NET-файлы

GrihaDash78-MGRBossMusicPack-1.0.0.zip    ≈ 59,6 МБ
  manifest.json, icon.png, README.md, CHANGELOG.md
  pack.json                               MGRBossPack 1.0.0, 12 треков
  audio\                                  10 файлов .mp3
```

### Состав репозитория

```text
MusicReplacer\                      исходники плагина (C#, netstandard2.1, BepInEx 5)
PackTool\                           исходники редактора паков (C#, WinForms, .NET 9)
LICENSE                             лицензия MIT (только код)
README.md                           этот файл
```

Сборка из исходников (нужен .NET SDK 9 и папка с игрой для `Assembly-CSharp.dll` и `Newtonsoft.Json.dll`):

```powershell
dotnet build MusicReplacer\NineSolsMusicReplacer.csproj -c Release -p:NineSolsPath="G:\SteamLibrary\steamapps\common\Nine Sols"
dotnet build PackTool\PackTool.csproj -c Release
```

Аудиофайлы (`*.mp3`, `*.ogg`, `*.wav`) в репозиторий не коммитятся — они лежат только в релизных архивах и на Thunderstore.

## 🙏 Благодарности

- **Red Candle Games** — Nine Sols.
- **Konami** и **PlatinumGames** — Metal Gear Rising: Revengeance и его саундтрек, треки которого используются в MGR-паке.
- **BepInEx** и **Harmony** — загрузчик плагинов и патчинг.
- **NAudio** и **NLayer** — декодирование MP3 и WAV.
- **BepInEx Configuration Manager** — настройки в игре.
- **Zvukogram.com / Suno** — royalty-free трек «Шторм над поднебесной» для `ExamplePack`.
- **Gale** и **r2modman** — менеджеры модов.
- [DeepSeek V4.1](https://deepseek.com/) — помощь в разработке плагина и PackTool.

## 📄 Дисклеймер

Это неофициальный фанатский мод. Проект не связан с Red Candle Games, Konami и PlatinumGames и не одобрен ими. Все права на Nine Sols принадлежат Red Candle Games; все права на музыку из Metal Gear Rising: Revengeance принадлежат Konami и PlatinumGames (и соответствующим правообладателям). Музыкальный пак MGR распространяется бесплатно, только как фанатская замена музыки для владельцев игры, и будет снят с публикации по требованию правообладателя. Исходный код плагина и PackTool распространяется по лицензии MIT (см. `LICENSE`); лицензия не распространяется на музыку и иные материалы третьих лиц. Мод не содержит исполняемых файлов Nine Sols и не изменяет их. Установка и использование — на ваш риск.
