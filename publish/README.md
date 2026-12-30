# iBases — publish / GitHub staging

| Папка / скрипт | Назначение |
|----------------|------------|
| `build.ps1` | Release-сборки win-x86 (framework-dependent и self-contained) |
| `pack-github.ps1` | Готовит `v<версия>/github-repo-<версия>/` и `v<версия>/github-releases-<версия>/` для ручной заливки |
| `framework-dependent/` | Выход FDD (нужен .NET 8 Desktop Runtime x86) |
| `self-contained/` | Выход SC (runtime внутри) |

Папки `v<версия>/` (внутри — staging для GitHub), `publish/framework-dependent/`, `publish/self-contained/`, `Backups/` — **локальные**, в git рабочего дерева не коммитятся.

## Пересборка артефактов

```powershell
.\publish\build.ps1
.\publish\pack-github.ps1 -Version 0.3.0
```

`pack-github.ps1` сам вызывает `build.ps1`, если выходных папок ещё нет (`-SkipBuild` — только упаковка).
