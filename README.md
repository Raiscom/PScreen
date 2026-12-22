# PScreen

[![Windows 10 и 11](docs/badges/windows.svg)](https://github.com/Raiscom/PScreen/releases/latest) [![.NET Framework 4.x](docs/badges/dotnet.svg)](#сборка-из-исходников) [![Лицензия MIT](docs/badges/license.svg)](LICENSE)

**Быстрые скриншоты с разметкой для Windows.** Нажмите Print Screen, выделите область, укажите стрелкой на нужное место и вставьте картинку в чат через Ctrl+V.

![Редактор PScreen: выделение, стрелка, нумерованные метки, маркер и пикселизация](docs/screenshots/editor.png)

[English below ↓](#english)

## Возможности

- **Захват области одной клавишей.** Кадр фиксируется в момент нажатия: всплывающие подсказки и меню не пропадут, пока вы тянете рамку.
- **Весь экран одним действием.** Двойной щелчок или Ctrl+A (сочетание можно поменять) выделяют монитор целиком.
- **Точная рамка.** Над выделением видны размеры в пикселях. Края и углы можно тянуть, а всю рамку — двигать мышью с Ctrl или стрелками на клавиатуре, даже после того, как вы нанесли пометки.
- **Несколько мониторов и HiDPI.** Работает на любом подключённом экране, с разным масштабом на разных мониторах (Per-Monitor DPI v2).
- **Разметка прямо на снимке:** стрелка, линия, прямоугольник, овал, текст, нумерованные шаги, маркер, пикселизация и чёрная плашка для личных данных. С Shift линии идут ровно под 45°, а фигуры становятся квадратами и кругами. Толщину линий и размер текста меняют кнопка на панели, клавиши [ и ] или колесо мыши. Цвет и размер запоминаются для следующих снимков.
- **Отмена и повтор** — Ctrl+Z и Ctrl+Y. Инструменты выбираются одной клавишей: A, L, R, O, T, N, H, P, B.
- **Копирование и сохранение.** Ctrl+C кладёт готовую картинку в буфер и возвращает фокус в окно, из которого вы начали снимок. Ctrl+S сохраняет PNG или JPEG через диалог или сразу в выбранную папку.
- **Настраиваемое сжатие.** Для PNG ползунок 0–100 % меняет только степень упаковки, пиксели сохраняются точно. Для JPEG он задаёт баланс между размером и качеством.
- **Русский и английский интерфейс**, свои горячие клавиши, значок в трее, запуск вместе с Windows и встроенная справка.
- **Всё локально.** PScreen не обращается к сети: снимки попадают только в буфер обмена и в папки, которые вы выбрали сами.

## Установка

1. Скачайте `PScreen.exe` со страницы [Releases](../../releases/latest).
2. Положите файл в удобную папку, например `%LOCALAPPDATA%\Programs\PScreen`, и запустите его.
3. При первом запуске откроется окно приветствия: в нём три шага до первого снимка и переключатель автозагрузки. Дальше PScreen живёт в области уведомлений рядом с часами. Если значка не видно, откройте список скрытых значков под стрелкой.

Установщик не нужен, программа весит около 200 КБ. Подходит Windows 10 или 11: нужный .NET Framework 4.x уже входит в состав системы.

> Файл не подписан цифровой подписью, поэтому при первом запуске Windows SmartScreen может показать предупреждение. Нажмите «Подробнее» → «Выполнить в любом случае» или соберите программу из исходников (см. ниже).

## Как пользоваться

1. Нажмите **Print Screen** (или выберите «Сделать снимок» в меню значка).
2. Зажмите левую кнопку мыши и протяните рамку вокруг нужной области.
3. Выберите инструмент на панели справа и нанесите пометки.
4. Нажмите **Ctrl+C** и вставьте снимок в сообщение через **Ctrl+V**. Или нажмите **Ctrl+S**, чтобы сохранить файл.

### Инструменты

| Клавиша | Инструмент | Как работает |
|---|---|---|
| A | Стрелка | Протяните от начала к точке, на которую нужно указать |
| L | Линия | Подчёркивание или соединение двух мест |
| R, O | Прямоугольник, овал | Обводка области от угла к углу |
| T | Текст | Щёлкните по снимку и введите подпись. Enter завершает ввод, Esc отменяет |
| N | Нумерованная метка | Каждый щелчок ставит следующий номер: 1, 2, 3… |
| H | Маркер | Полупрозрачная заливка, текст под ней остаётся читаемым |
| P | Пикселизация | Крупные квадраты вместо деталей: подходит для лиц и фона |
| B | Скрыть область | Сплошная чёрная плашка. Для паролей и номеров карт надёжнее пикселизации |
| — | Цвет | Цвет следующих пометок. У маркера цвет хранится отдельно |

### Клавиши

| Действие | Клавиши | Можно изменить |
|---|---|---|
| Захват области | Print Screen | да |
| Выделить весь экран | Ctrl+A | да |
| Выделить весь экран мышью | Двойной щелчок | нет |
| Копировать снимок | Ctrl+C | да |
| Сохранить снимок | Ctrl+S | да |
| Отменить / вернуть пометку | Ctrl+Z / Ctrl+Y | нет |
| Ровная линия, квадрат, круг | Shift при рисовании | нет |
| Толщина линий и размер текста | [ и ], колесо мыши | нет |
| Переместить рамку | Ctrl + перетаскивание, стрелки (Shift — шаг 10 px) | нет |
| Изменить размер рамки | Ctrl+стрелки | нет |
| Закрыть снимок | Esc | нет |

Клавиша захвата работает глобально, пока PScreen запущен. Остальные действуют только в редакторе. Кнопка «По умолчанию» в «Настройки → Горячие клавиши» возвращает стандартные сочетания.

## Скриншоты

| Настройки | Горячие клавиши |
|---|---|
| ![Общие настройки](docs/screenshots/settings.png) | ![Горячие клавиши](docs/screenshots/hotkeys.png) |
| **Встроенная справка** | **О программе** |
| ![Помощь](docs/screenshots/help.png) | ![О программе](docs/screenshots/about.png) |

Окно приветствия при первом запуске:

![Окно приветствия](docs/screenshots/welcome.png)

Меню значка в трее:

![Меню в области уведомлений](docs/screenshots/tray.png)

## Частые вопросы

**Print Screen открывает «Ножницы», а не PScreen.** В Windows 11 клавишу Print Screen может забирать встроенный инструмент. Откройте «Параметры → Специальные возможности → Клавиатура», выключите открытие захвата экрана клавишей Print Screen и перезапустите PScreen. Можно и просто назначить другую клавишу в «Настройки → Горячие клавиши». PScreen сам подскажет, если заметит такой конфликт.

**Как сохранять серию снимков без диалога?** В «Настройки → Общие» включите «Сохранять без диалога» и выберите папку. «Сохранить» будет сразу записывать файл с датой и временем в имени, а щелчок по уведомлению откроет папку.

**Где хранятся настройки?** В файле `%LOCALAPPDATA%\PScreen\settings.xml`. Автозагрузка включается через раздел реестра `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` только для вашей учётной записи. Права администратора не нужны. Рядом лежит короткий журнал `pscreen.log`: в нём только время запусков, выхода и ошибки. По нему видно, запускался ли PScreen вместе с Windows.

**Как полностью закрыть программу?** Щёлкните по значку в трее и выберите «Выйти из PScreen». Крестик окна настроек только прячет окно. Повторный запуск `PScreen.exe` открывает настройки уже работающей копии.

**Как удалить?** Выключите автозагрузку в настройках, выйдите из PScreen и удалите `PScreen.exe` и папку `%LOCALAPPDATA%\PScreen`.

## Сборка из исходников

Visual Studio и .NET SDK не нужны: используется компилятор C#, который входит в .NET Framework 4.x.

```powershell
git clone https://github.com/Raiscom/PScreen.git
cd PScreen
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Скрипт соберёт `PScreen.exe` в корне репозитория.

### Структура

```
src/
  App.cs              точка входа, значок в трее, глобальная горячая клавиша
  CaptureWindow.cs    оверлей захвата: рамка, инструменты, копирование и сохранение
  Drawing.cs          пометки, пикселизация, рендеринг результата, кнопки и панели
  PngOutput.cs        собственный PNG-кодировщик (все пять фильтров PNG)
  Preferences.cs      настройки, атомарная запись файлов, автозагрузка
  SettingsWindow.cs   окно настроек (WinForms + WPF)
  SettingsView.xaml   разметка окна настроек и встроенной справки
  Strings.cs          английский перевод интерфейса
  TrayMenu.cs         меню значка в области уведомлений
  app.manifest        Per-Monitor DPI v2, запуск без прав администратора
build.ps1             сборка через csc.exe из .NET Framework
```

История изменений — в [CHANGELOG.md](CHANGELOG.md).

## English

PScreen is a lightweight screenshot tool for Windows. Press Print Screen, select a region, annotate it and paste the result into a chat with Ctrl+V. It is a single ~180 KB executable, needs no installer and works fully offline. The interface is available in English and Russian (Settings → General → Language).

![PScreen editor in English](docs/screenshots/editor-en.png)

- **Tools:** arrow (A), line (L), rectangle (R), oval (O), text (T), numbered steps (N), highlighter (H), pixelate (P) and a solid redaction box (B). The size button, the [ and ] keys or the mouse wheel change the line width and text size; colors and size are remembered.
- **Editing:** double-click or Ctrl+A to select the whole monitor, Ctrl+Z / Ctrl+Y to undo and redo, Shift for straight lines, squares and circles, Ctrl+drag or the arrow keys to move the frame, Ctrl+arrows to resize it.
- **Output:** Ctrl+C copies the image and returns focus to your previous window; Ctrl+S saves PNG or JPEG through a dialog or straight into a chosen folder.
- **First run:** a welcome screen shows the three steps to a first screenshot and lets you turn on start with Windows.
- **Settings:** custom hotkeys with a Defaults button, PNG/JPEG compression, quick save folder, language, start with Windows. Stored in `%LOCALAPPDATA%\PScreen\settings.xml`.

![PScreen settings in English](docs/screenshots/settings-en.png)

**Install:** download `PScreen.exe` from [Releases](../../releases/latest) and run it. Windows 10 or 11 with the built-in .NET Framework 4.x is enough. The file is not code-signed, so SmartScreen may warn you on the first run.

**Print Screen opens the Snipping Tool?** On Windows 11 turn off "Use the Print screen key to open screen capture" in Settings → Accessibility → Keyboard, or choose another capture key in PScreen.

**Build:** `powershell -ExecutionPolicy Bypass -File .\build.ps1` — uses the C# compiler that ships with .NET Framework, no Visual Studio required.

## Лицензия / License

[MIT](LICENSE) © 2026 [Raiscom](https://github.com/Raiscom)
