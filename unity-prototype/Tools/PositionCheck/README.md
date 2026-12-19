# 第五章位置控制：实际 Python / C# 闭环检查

在 Unity 工程目录运行：

```powershell
dotnet build Tools/PositionCheck/PositionCheck.csproj --configuration Release
python Tools/PositionCheck/check.py
```

需要 .NET 9 与系统 Python（只用标准库）。不启动 Unity 或浏览器，也不执行安装器。

`Program.cs` 直接编译实际 `PositionControlModel.cs` 和 `PidVelocityModel.cs`，通过 JSON 行接收重置、参考值、开始/停止和每拍期望力，再返回真实 C# 模型状态。它没有另写一套 Python 控制器或位置模型。Python 驱动直接加载软件的 `Web/PidLesson/public/default_position.py`，每拍实际调用 `control(target, position, velocity, dt)`，将其结果送入 C#；积分和上一拍速度保存在这个真实函数的全局状态中。

## 本轮结果

**26 项检查、6,500 个完整 Python→C# 闭环步通过**。固定目标均运行 20 秒；目标切换使用同一个 Python 控制器实例，未在切换时偷换积分状态。

| 目标或过程 | 最终位置误差 | 最终速度绝对值 |
| --- | --- | --- |
| +1 m / −1 m | 3.13×10⁻⁶ m 以下 | 1.65×10⁻⁶ m/s 以下 |
| +1.5 m / −1.5 m | 5.21×10⁻⁶ m 以下 | 2.74×10⁻⁶ m/s 以下 |
| +1→−1→+1 m；后两段各 20 秒 | 7.95×10⁻⁶ m 以下 | 4.18×10⁻⁶ m/s 以下 |

所有控制轨迹均未触碰 ±2.4 m 边界。检查同时确认先明显加速、随后减速停位，最后两秒速度低于 0.01 m/s；目标改变不会直接改写位置或电机出力。参考速度限幅为 ±1 m/s，不意味着物理实际速度不可能有轻微超调。

另外覆盖：默认静止、参考限幅、非法输入原子拒绝、零力在非零目标下仍不动、暂停保留延迟队列、重置清空残留力、两侧越界停止且必须重置后继续。

作为包装层的一项独立数值检查，另用一条 180 拍分段力轨迹，按 0.2 ms RK4 同时积分位置、速度、电机力，与实际 C# 输出对照，最大差约 **2.85×10⁻¹⁴**。这不重复声称电机模块的全部历史测试重新执行。

输出为 [result.json](../../Logs/Verification/position-check/result.json) 与 `trajectories.csv`。报告记录生产源码、实际 Python、测试代码及 CSV 的 SHA256，并确认整个运行期间源码未改变。数值与进程内 Python 检查不替代原生 WebView、Pyodide 或 Unity 界面的真实交互验证。
