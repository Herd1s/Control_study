# 编程课草稿、入门记录与本地 HTTP 检查

直接链接实际 `PidDraftStore.cs` 和 `PidLocalServer.cs`，只替换 `CartProfileStore.ProfileDirectory` 为本次报告目录内的独立测试资料夹。不读取真实学习资料、不启动 Unity 或 WebView、不访问外部网站、不安装依赖。

在 Unity 工程目录执行：

```powershell
dotnet run --project Tools/PidStorageCheck/PidStorageCheck.csproj --configuration Release -- Logs/Verification/curriculum-storage-check/result.json
```

需要 .NET 9 SDK。报告记录源码 SHA256、检查结果和独立测试资料位置；保留测试资料便于核查，不自动递归删除目录。

覆盖范围：

- 草稿的 Unicode、emoji、缩进、空白和 UTF-8 BOM；64 KiB 按字节限制与越界拒绝。
- 正常备份、损坏或缺失主文件恢复、两份都损坏时的例子与警告；读取不写文件。
- 显式保存保留损坏原件且不覆盖有效备份，文件锁下的失败原子性，临时文件清理。
- 小车照片、外观、学习记录、设置和其他学员资料保持不变。
- 四个编程章节分别使用 `pid-controller.py`、`position-controller.py`、`balance-controller.py` 和 `lqr-controller.py`。
- 第四关入门记录按学员存档独立保存。检查新存档、已有自写稿和小节的旧存档、关闭进度恢复和标记异常，确认原有代码与小节不被改写。
- 无效章节编号不产生读写；某章缺少草稿时使用该章示例，不借用另一章的代码。每章损坏恢复、显式修复、空草稿、字节限制和文件锁失败均保留其他章节原件。
- loopback 随机前缀、MIME、完整资源、HEAD、查询参数、跨目录路径拒绝及并发。
- `Dispose` 取消未完成请求、拒绝新连接、释放监听端口及重复调用。

这些检查不覆盖 Unity 的退出握手、原生窗口消息到达时序、Monaco 编辑、Pyodide 执行或实际 GUI 操作；相关结果需另行记录。

0.11.4 共 **164 项通过**，包含 8 项与入门记录有关的检查。报告包含实际存储和 HTTP 服务源码及检查程序的哈希。Windows 应用内的首次进入与重新启动另见 [check_speed_intro_windows.py](../check_speed_intro_windows.py)。
