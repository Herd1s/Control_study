# 第四章电机与延迟模型的 PID 扫参

本工具直接编译实际 `Assets/ControlLab/Scripts/PidVelocityModel.cs`，记录完整控制拍轨迹；Python 交叉检查执行实际 `Web/PidLesson/public/default_pid.py`，使用独立队列和三状态解析实现逐步比较。它不启动 Unity，不操作学员资料，也不替代 Windows 界面验收。

## 复跑

需要 .NET 9 SDK 与 Python 3，Python 部分只用标准库。在 **Unity 工程目录**运行：

```powershell
dotnet run --project Tools/PidGainCheck/PidGainCheck.csproj --configuration Release -- .
python Tools/PidGainCheck/crosscheck.py --project-root .
```

默认输出到 **`Logs/Verification/pid-motor-gain-audit`**，不会覆盖旧 0.5.0 的 `pid-dynamics-audit`。再次执行会覆盖新目录中的同名报告，不删除其他文件。保留上次结果时，可以显式指定新目录：

```powershell
dotnet run --project Tools/PidGainCheck/PidGainCheck.csproj --configuration Release -- . Logs/Verification/pid-motor-gain-recheck
python Tools/PidGainCheck/crosscheck.py --project-root . --output Logs/Verification/pid-motor-gain-recheck
```

C# 报告保存实际模型、默认 Python 的 SHA-256 和物理参数。Python 比较前重新核对源文件，变更后需重新运行 C#，不把旧报告当作当前源码证据。

## 覆盖工况

**24 种工况，每种 1500 步、30 秒模拟时间，总计 36,000 步**：

- 纯 P：4、30、50、100、120、200、1000。
- 默认 PID：4、2、0.1；I 为 30/50，搭配 P=4/30；D 为 1/5，搭配 P=4、I=2 或 P=30、I=0。
- 负目标、15 秒时正负反向、恒 ±6 N、超限 1,000,000 N、零指令、先推 2 秒再零指令滑行。

| 文件 | 内容 |
| --- | --- |
| `source-model-result.json` | 每工况峰值、末 5 秒范围/平均/峰峰值/穿越次数、推力范围、参数与哈希 |
| `source-model-samples.csv` | 所有 36,000 步；case、step、time、target、velocity、position、force、command、commanded、delayed |
| `crosscheck-result.json` | 实际 Python 控制器及独立队列/解析模型的逐步比较；误差达 1e-9 时失败；含前 8 秒摘要 |
| `trajectories-20s.csv` | 每工况前 20 秒，列为 case、kp、ki、kd、step、time、target、v、force、x、commanded、delayed |

`command` 是控制器原始返回值；`commanded` 是入队前限幅后的请求；`delayed` 是本拍电机接收的延迟请求；`force` 是**本拍末实际电机推力**，不可把它当作整拍恒力。CSV 不做降采样或平滑。

报告的 `passed` 表示执行完成且状态有限、力在限幅内；同时必须查看 `crosscheck-result.json` 的比较结果，不能将成功计算理解为所有增益都会稳定。独立的细步长 RK4 验证在 [PidCheck](../PidCheck/README.md) 中，不能用两个相同形式的解析实现相符代替数值积分交叉验证。

## 新模型的含义

```text
u = clip(Python 返回值, −6, +6)
u_delayed[k] = u[k−2]，启动前为 0
0.12·dF/dt = u_delayed − F
1·dv/dt = F − 0.8·v
 dx/dt = v
```

固定周期 20 ms、指令延迟 40 ms、电机响应时间常数 120 ms。参数是代表性教学驱动设置，没有用真实小车标定；不是为了“某个 kp 一定振荡”添加波形。完整假设见 [电机模型说明](../../Documentation/PID_MOTOR_MODEL.md)。

本轮典型结果（目标 1 m/s）：

| kp / ki / kd | 表现 |
| --- | --- |
| 4 / 0 / 0 | 经电机瞬态后稳定在 0.833333 |
| 30 / 0 / 0 | 末 5 秒约 0.655703～1.255452，持续振荡 |
| 4 / 2 / 0.1 | 峰值 1.010823，20 秒 0.999994，默认示例仍稳定 |
| 4 / 30 / 0 | 强积分导致明显持续波动，末段约 0.139421～1.787353 |
| 4 / 2 / 1 | 峰值 1.023505，最终稳定；这与旧即时推力模型的同参数结果不同 |
| 4 / 2 / 5 | 微分继续增加后出现波动，不能把 D 理解为越大越好 |

旧即时推力模型的单极点及 49.60/100.00 阈值不再适用。稳定闭环下的纯 P 平衡关系仍为 `kp/(kp+0.8) × target`；若闭环持续振荡，不能拿这条平衡公式当实际最终速度。

**穿越目标次数为 0 不代表没有波动**；同时看峰峰值、相邻变化和时间曲线。GUI 遥测约 50 ms 发布，可能跳过控制拍，不能代替这里完整的 20 ms 数据。初始超调、最后 5 秒统计与前 20 秒导出分别描述不同时间范围。
