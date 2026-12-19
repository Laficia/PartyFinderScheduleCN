# Party Finder

《最终幻想 XIV》国服（API 15）招募助手，输入 `/zm` 打开面板。

- **定时排班**：按北京时间设置每日招募时段，到点自动发布、续期和结束，支持中断与恢复当前班次。
- **自动续期**：可为正在进行的手动招募开启独立自动续期，接近到期时自动刷新剩余时间。
- **预设与防锁位**：支持保存「直发」与「草稿」两类预设，提供防锁位与八人招募一键锁驯兽师。
- **留言检查**：实时标红国服屏蔽词并提供安全改写，按游戏字体检查 2 行 / 192 字节上限，支持插入游戏图标。

## 安装

在国服卫月「设置 → 第三方插件库」添加统一主订阅库：

```text
https://raw.githubusercontent.com/Laficia/DalamudPlugins/main/pluginmaster.json
```

刷新后搜索 **Party Finder** 安装。

## 本地编译

```powershell
dotnet build .\src\PartyFinderScheduleCN.csproj -c Release
dotnet run --project .\tests\ScheduleChecks.csproj -c Release
```
