# iBases

Быстрый запуск информационных баз **1С:Предприятия** для Windows 10/11.  
Взаимозаменяем со штатным «Запуск 1С:Предприятия», общий `%APPDATA%\1C\1CEStart\ibases.v8i`.

![iBases](Assets/screenshot.png)

![.NET](https://img.shields.io/badge/.NET-8-512BD4)
![Platform](https://img.shields.io/badge/platform-Windows%20x86-0078D4)
![License](https://img.shields.io/badge/license-MIT-green)

## Возможности

- Список / дерево баз как в штатном лаунчере; CRUD для локальных (`External=0`)
- Избранное, комментарии и значки баз (только UI-prefs, штатный список не портится)
- Поиск без учета раскладки (RU/EN); ↓/↑ по совпадениям; Ctrl+Enter — запуск
- ПКМ «Показывать только избранные» (F8) и «Показывать последние выбранные» (F9)
- Запуск 1С:Предприятие / Конфигуратор / с параметрами; режим Thin/Thick/Web в ПКМ
- Обычный запуск без автоподстановки `/N`: окно входа показывает 1С, как штатный лаунчер
- Обслуживание: очистка кэша конфигурации и настроек входа, фактическая версия платформы

## Требования

| Сборка | Нужно на ПК |
|--------|-------------|
| **framework-dependent** | Windows 10/11 x86-совместимый ПК + [.NET 8 Desktop Runtime **x86**](https://dotnet.microsoft.com/download/dotnet/8.0) |
| **self-contained** | Windows 10/11 (runtime внутри ZIP) |

Установленная платформа 1С нужна для запуска баз (лаунчер стартует `1cv8` / `1cv8c`).

## Установка

1. Скачайте ZIP из [Releases](https://github.com/yurymikitchuk/iBases/releases/latest).
2. Распакуйте в любую папку.
3. Запустите `iBases.exe`.

## Сборки в релизе

| Файл | Описание |
|------|----------|
| `iBases-*-win-x86-framework-dependent.zip` | Нужен .NET 8 Desktop x86 |
| `iBases-*-win-x86-self-contained.zip` | Runtime внутри |

## Сборка из исходников

```powershell
dotnet build iBases.sln -c Release
# или publish-скрипты:
.\publish\build.ps1
.\publish\pack-github.ps1 -Version 0.3.0
```

## Infostart

Статья: [iBases — альтернатива стандартному запуску информационных баз](https://infostart.ru/1c/tools/2867187/)

[![Infostart](https://infostart.ru/bitrix/templates/sandbox_empty/assets/tpl/abo/img/logo.svg)](https://infostart.ru/1c/tools/2867187/)

## Лицензия

MIT — см. [LICENSE](LICENSE).
