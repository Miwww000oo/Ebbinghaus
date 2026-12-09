# 架构说明

## 1. 分层与依赖方向

```
Ebbinghaus.App (WinUI 3, View + ViewModel)
        │  只依赖 Application 的接口与 Models
        ▼
Ebbinghaus.Application (用例编排: MemoryItemService / ReviewService / StatisticsService / DeckService / SettingsService)
        │  只依赖 Domain 实体与抽象
        ▼
Ebbinghaus.Domain (实体 / 调度算法 / 内容模型 / 统计纯函数) —— 无任何外部依赖
        ▲
        │  实现 Application 定义的抽象
Ebbinghaus.Infrastructure (EF Core + SQLite / 文件存储 / 设置 / 备份 / 组合根)
```

依赖规则（CI 可用架构测试守住）：

1. Domain 不引用任何 NuGet 包，不引用 Application / Infrastructure；
2. Application 只引用 Domain，不出现 EF Core、Windows 命名空间；
3. Infrastructure 实现 Application 的抽象，可以引用 EF Core；
4. App 只通过 `EbbinghausServices`（组合根）拿服务，不直接 new 仓储。

## 2. 目录结构

```
src/Ebbinghaus.Domain/
  Entities/     MemoryItem, Deck, ReviewState, ReviewLog, Attachment, SettingEntry
  Algorithms/   IReviewScheduler, Sm2ReviewScheduler, ReviewRating, ReviewSchedulerOptions
  Content/      MemoryContent, MemoryContentCodec, TagSet
  Statistics/   StudyStatistics, StudyStatisticsCalculator

src/Ebbinghaus.Application/
  Abstractions/ 仓储接口 + 服务接口 + IClock + IFileStorage + ISettingStore
  Models/       MemoryItemSummary / MemoryItemDetail / SaveCardRequest / ReviewCard / ReviewReceipt
  Services/     MemoryItemService / ReviewService / StatisticsService / DeckService

src/Ebbinghaus.Infrastructure/
  Data/         DbContext, 映射, AppDataPaths
  Repositories/ 五个仓储实现
  Storage/      LocalFileStorage（附件落盘）
  Settings/     EfSettingStore + SettingsService
  Backup/       ZipBackupService
  Composition/  EbbinghausServices（唯一组合根）

src/Ebbinghaus.App/
  Views/        Dashboard / Library / CardEditor / Review / Statistics / Calendar / Settings
  ViewModels/   每个页面一个 VM（CommunityToolkit.Mvvm）
```
## 3. 数据模型

```
Deck 1 ──── n MemoryItem 1 ──── 1 ReviewState
                    │ 1
                    ├── n ReviewLog      (每次评分一条，只增不改)
                    └── n Attachment     (只存相对路径 + 元数据)
SettingEntry (key/value)
```

约定：

- 主键统一 `Guid`（为未来云同步、离线合并预留）；
- 所有业务时间 `DateTimeOffset`，落库统一 UTC，只在展示层转本地；
- 软删除用 `DeletedAt`，查询层统一过滤；`Version` 字段每次写 +1，用于乐观并发/同步冲突检测；
- 卡片正文存 `ContentJson`（System.Text.Json），另存一份压平的 `SearchText` 供 LIKE 检索；
- 标签存 `TagsCsv` 形如 `,英语,四级,`，便于 `LIKE '%,英语,%'` 精确匹配；
- 附件文件本体在应用数据目录 `attachments/yyyy/MM/`，数据库只存相对路径。

## 4. 关键流程

**录入**：App → MemoryItemService.CreateAsync
→ 组装 MemoryContent → 生成 Title / ContentJson / SearchText / TagsCsv
→ 同时创建 ReviewState（NextReviewAt = now，新卡立即可复习）→ 一次 SaveChanges。

**复习**：ReviewPage 取队列 → ReviewService.GetQueueAsync
→ 到期 ReviewState（NextReviewAt <= now）按时间升序 + 新卡最多 20 张
→ 评分 → Sm2ReviewScheduler.ScheduleNext → ReviewState.Apply + 写 ReviewLog → 回执「下次 X 天后」。

**统计**：StatisticsService 取「近 400 天日志」一次性算出今日完成、连续天数、留存率、14 天趋势；
纯计算在 StudyStatisticsCalculator，可脱离数据库单测。

**备份**：ZipBackupService.ExportAsync
→ SQLite 用 `VACUUM INTO` 生成一致性快照（失败退化为文件复制）
→ 连同 attachments 一起打包 + manifest.json（版本、时间、卡片数、附件数）
→ 恢复前自动生成 safety snapshot，避免误覆盖。

## 5. 设计决策记录

| 决策 | 原因 |
| --- | --- |
| 调度算法只放在 Domain | 唯一变更点，改算法不影响 UI 与存储；测试直接打纯函数 |
| 不引入 DI 容器 | 单进程桌面应用，组合根 `EbbinghausServices` 静态工厂足够，减少包依赖与启动开销 |
| 正文用 JSON 而非多表 | 卡片形态（单词/问答/图文/混合）差异大，多表会导致大量空列与联表；JSON 便于演进 |
| 搜索用冗余 SearchText 列 | SQLite 无全文索引时的最简方案；后续可平滑换 FTS5 |
| 时间一律 UTC + DateTimeOffset | 换机器、跨时区、夏令时都不会错位；备份还原后时间仍正确 |
| 软删除 | 误删可恢复，并且未来同步需要墓碑记录 |