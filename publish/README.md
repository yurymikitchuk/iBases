# iBases — publish / GitHub staging

| Папка / скрипт | Назначение |
|----------------|------------|
| `build.ps1` | Release-сборки win-x86 (framework-dependent и self-contained) |
| `pack-github.ps1` | Готовит `github-repo/` и `github-releases/` для ручной заливки |
| `framework-dependent/` | Выход FDD (нужен .NET 8 Desktop Runtime x86) |
| `self-contained/` | Выход SC (runtime внутри) |

Папки `github-repo/`, `github-releases/`, `publish/framework-dependent/`, `publish/self-contained/` — **локальные**, в git рабочего дерева не коммитятся.

## Пересборка артефактов

```powershell
.\publish\build.ps1
.\publish\pack-github.ps1 -Version 0.1.0
```

`pack-github.ps1` сам вызывает `build.ps1`, если выходных папок ещё нет (`-SkipBuild` — только упаковка).
