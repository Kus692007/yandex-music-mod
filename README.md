# Yandex Music Mod

Неофициальный локальный мод для десктопной **Яндекс Музыки**: оптимизация ресурсов, свои фоны и встроенная панель настроек.

![Главный экран](docs/main.png)

![Панель настроек](docs/panel.png)

> Не аффилировано с Яндексом. Мод не меняет сеть, авторизацию, токены и API — только локальное оформление.

## Платформы

| Платформа | Статус | Установщик |
| --- | --- | --- |
| **Windows 10/11 x64** | ✅ Поддерживается | `YandexMusicMod-v1.4.0.zip` |
| **Linux x64** (Ubuntu 22.04+/Debian 11+, официальный DEB) | ✅ Поддерживается | `YandexMusicMod-linux-v1.4.0.tar.gz` |
| **macOS 12+** (Apple Silicon и Intel, universal) | 🧪 Экспериментально | `YandexMusicMod-macos-v1.4.0.tar.gz` |
| **Android** | ❌ Не поддерживается | — |

Поддерживаемая версия Яндекс Музыки: **5.133.2** (актуальная; совместимо с 5.131.0 и 5.132.0) для Windows/Linux/macOS. Установщик проверяет ключевые фрагменты кода и хеши целостности: на неподдерживаемой версии он аккуратно откажется или предупредит.

> **Android:** официальное приложение Яндекс Музыки нативное (не Electron), поэтому этот мод к нему неприменим. Модификация APK требует пересборки/подписи, ломает проверки целостности и создаёт риск блокировки аккаунта. Подробнее — [platform/android/README.txt](platform/android/README.txt).

## Возможности

- **Экономия ресурсов** — отключает CSS-анимации/переходы и `backdrop-filter`, ускоряет интерфейс. На «Моей волне» нагрузка на CPU в тестах падала в 10–14 раз.
- **Скрытие визуализатора «Моей волны»** — убирает тяжёлый canvas-фон на главной.
- **Свои фоны** — статичная картинка на весь экран + полупрозрачные панели, сайдбар и плеер.
- **Встроенная панель «Настройки мода»** — кнопка внизу левой колонки, над профилем:
  - тумблеры: экономия ресурсов, скрытие визуализатора, скрытие полос прокрутки, случайный фон при запуске;
  - галерея фонов с миниатюрами и переключением в один клик;
  - слайдеры затемнения фона и плотности панелей;
  - кнопки «Обновить список фонов», «Открыть папку фонов», «Открыть папку мода», «Перечитать config.json».
- **Меню в трее** — правый клик по иконке в трее → «Оформление и оптимизация».
- **Без Python на Windows** — установщик `YandexMusicMod.exe` написан на C# и использует встроенный .NET Framework.

## Установка

### Windows

1. Скачай [`YandexMusicMod-v1.4.0.zip`](https://github.com/Kus692007/yandex-music-mod/releases/download/v1.4.0/YandexMusicMod-v1.4.0.zip) (или из [Releases](https://github.com/Kus692007/yandex-music-mod/releases/latest)) и распакуй.
2. Полностью закрой Яндекс Музыку: правый клик по иконке в трее → **«Закрыть приложение»**.
3. Запусти **«Установить мод.bat»**.
4. Если Windows SmartScreen предупредит (exe без подписи): **«Подробнее» → «Выполнить в любом случае»**.
5. Запусти Яндекс Музыку. Внизу левой колонки появится **«Настройки мода»**.

### Linux

Требования: официальная Яндекс Музыка для Linux (DEB), `python3`, права root.

```bash
# 1. Закрыть Яндекс Музыку
# 2. Распаковать архив и запустить:
tar -xzf YandexMusicMod-linux-v1.4.0.tar.gz
cd YandexMusicMod-linux-v1.4.0
sudo ./install.sh
```

Установщик найдёт приложение в `/opt/Яндекс Музыка` или `/opt/yandex-music`, сделает бэкап и пропатчит `resources/app.asar`. Настройки и фоны будут в `~/.config/YandexMusicMod`.

Удаление: `sudo ./uninstall.sh`, проверка: `./status.sh`.

### macOS (Apple Silicon / Intel)

Требования: macOS 12+, официальная Яндекс Музыка (universal DMG), `python3` (например, из `xcode-select --install`), права root. **Статус: экспериментально.**

```bash
tar -xzf YandexMusicMod-macos-v1.4.0.tar.gz
cd YandexMusicMod-macos-v1.4.0
sudo ./install.sh
```

Скрипт патчит `app.asar`, обновляет `ElectronAsarIntegrity` в `Info.plist`, затем переподписывает приложение ad-hoc (`codesign --force --deep --sign -`) и снимает quarantine. Из-за локальной подписи Gatekeeper может попросить открыть приложение через правый клик → «Открыть». Удаление: `sudo ./uninstall.sh`.

Если приложение установлено не в `/Applications`, путь можно указать так:

```bash
sudo YM_APP="/Applications/Яндекс Музыка.app" ./install.sh
```

## Свои фоны

- Windows: `%APPDATA%\YandexMusicMod\backgrounds`
- Linux: `~/.config/YandexMusicMod/backgrounds`
- macOS: `~/Library/Application Support/YandexMusicMod/backgrounds`

Форматы: `.jpg .jpeg .png .webp .gif .bmp .avif`. Лучше статичные JPG/PNG/WebP 1920×1080 или больше. Картинки никуда не загружаются.

## Настройки (`config.json`)

```json
{
  "optimize": true,
  "hideVisualizer": true,
  "hideScrollbars": false,
  "randomBackground": false,
  "background": "default.jpg",
  "dim": 0.3,
  "panelOpacity": 0.5
}
```

| Поле | Описание |
| --- | --- |
| `optimize` | Экономия ресурсов: без анимаций, переходов и `backdrop-filter` |
| `hideVisualizer` | Скрывать canvas-визуализатор «Моей волны» |
| `hideScrollbars` | Скрывать полосы прокрутки |
| `randomBackground` | Случайный фон из папки `backgrounds` при каждом запуске |
| `background` | Имя файла фона или `""` (без фона) |
| `dim` | Затемнение фона: `0.00`–`0.85` |
| `panelOpacity` | Плотность панелей: `0.15`–`0.90` (меньше — прозрачнее) |

После ручной правки файла нажми **«Перечитать config.json»** в панели или в трее (либо перезапусти приложение).

## Обновления и удаление

При обновлении Яндекс Музыки её файлы заменяются на оригинальные, и мод исчезает.

- **Windows:** закрой приложение, запусти `install.bat` в `%APPDATA%\YandexMusicMod` (или снова «Установить мод.bat»). Удаление — `uninstall.bat`.
- **Linux:** закрой приложение, снова `sudo ./install.sh`. Удаление — `sudo ./uninstall.sh`.
- **macOS:** закрой приложение, снова `sudo ./install.sh`. Удаление — `sudo ./uninstall.sh`.

Настройки, фоны и бэкап сохраняются в папке мода.

## Как это работает

- `src/runtime.js` вшивается в `index.js` внутри `app.asar`:
  - регистрирует протокол `ymmod://` для фонов и локального API настроек;
  - добавляет пункты в меню трея;
  - при `dom-ready` вставляет CSS и загружает панель `ui.js` / `ui.css`.
- **Windows** (`src/YandexMusicMod.cs`): после пересборки `app.asar` пересчитывает SHA-256 файла и блоков в заголовке и обновляет 64-символьный хеш заголовка в ресурсе `INTEGRITY` внутри `exe`.
- **Linux** (`platform/patcher.py`): патчит `resources/app.asar`; на Linux нет встроенного хеша заголовка в бинарнике, но хеши файлов внутри asar пересчитываются.
- **macOS** (`platform/patcher.py` + `install.sh`): патчит `app.asar` и `ElectronAsarIntegrity` в `Info.plist`, затем переподписывает `.app` ad-hoc.
- Другие файлы `app.asar` не изменяются, только `index.js` + его хеши в заголовке.

### Безопасность и бан

- Мод не изменяет сетевые запросы, авторизацию, токены, данные устройства, версию клиента и не обходит платные функции.
- На Windows/macOS меняется локальный хеш целостности, поэтому оригинальная цифровая подпись приложения перестаёт действовать (на Linux подпись пакета не трогается, но файлы отклоняются от пакета).
- Формально модификация приложения ограничена лицензионным соглашением Яндекса, поэтому 100% гарантии нет. Риск бана минимален, но используй на свой страх и риск.
- Linux/macOS-версии проверены статически (структура asar, хеши, Info.plist); полноценный запуск на этих ОС автор не тестировал. Если что-то не работает — приложи `mod.log`/вывод консоли в issue.

## Сборка из исходников

### Windows

Нужен Windows и встроенный .NET Framework 4.x (`csc.exe`). Python не требуется.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Создаёт `build/YandexMusicMod-v1.4.0/` и `dist/YandexMusicMod-v1.4.0.zip`.

### Linux / macOS пакеты

Нужен Python 3:

```bash
python platform/build.py
```

Создаёт `dist/YandexMusicMod-linux-v1.4.0.tar.gz` и `dist/YandexMusicMod-macos-v1.4.0.tar.gz`.

Структура репозитория:

```text
src/
  YandexMusicMod.cs   установщик/восстановитель для Windows (C#)
  runtime.js          код мода для main-процесса Electron
  ui.js, ui.css       встроенная панель настроек
platform/
  patcher.py          кросс-платформенный патчер Linux/macOS
  build.py            сборка Linux/macOS архивов
  linux/              install.sh, uninstall.sh, status.sh, README.txt
  macos/              install.sh, uninstall.sh, status.sh, README.txt
  android/            почему Android не поддерживается
package/
  config.json         настройки по умолчанию
  README.txt          инструкция для Windows-архива
  backgrounds/        встроенный фон default.jpg
  Установить мод.bat  запуск установщика Windows
dist/
  YandexMusicMod-v1.4.0.zip
  YandexMusicMod-linux-v1.4.0.tar.gz
  YandexMusicMod-macos-v1.4.0.tar.gz
docs/                  скриншоты
build.ps1              сборка Windows
```
