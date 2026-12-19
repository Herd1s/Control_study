# 第三章手动推力检查

第三章由学员选择推力，第四章由 Python 根据速度误差计算推力。两章共用 `PidVelocityModel.cs`，在连续轨道上记录累计位移。第三章的 `VelocityCartModel.cs` 负责保存当前推力请求、每个控制周期采样，以及撤力后的休眠。

在 Unity 工程目录用 .NET 9 SDK 或兼容版本运行以下命令。

```powershell
dotnet run --project Tools/VelocityCheck/VelocityCheck.csproj --configuration Release
```

默认报告位于 `Logs/Verification/force-v08-model/result.json`，记录通过情况、源文件 SHA-256、轨迹示例和积分误差。需要保留不同运行的结果时，在命令末尾加 `-- Logs/Verification/force-recheck/result.json` 指定新的报告路径。工具直接编译两个模型，只检查数值与状态，界面和动画还需运行 Windows Player 检查。

## 滑块如何驱动小车

- `SetForce` 更新 `RequestedForce`，范围为 −6～+6 N。每隔 0.02 s，`Tick` 将请求采样为 `CommandedForce`。经过 0.04 s 后，`DelayedForce` 到达电机输入端。实际推力 `AppliedForce` 按 0.12 s 的时间常数变化。
- 小车质量为 1 kg，线性阻力系数为 0.8 N·s/m。向右为正，合力为 `AppliedForce − 0.8 × V`，加速度为合力除以质量。持续施加 +0.8 N，速度会逐渐接近 +1 m/s。
- `ClearCommand` 只把请求调为零。延迟队列中的命令与电机余力仍会产生作用，小车随后受阻力减速。反向推时，推力和速度可以暂时指向相反的方向。
- 撤力且延迟队列已排空后，若速度绝对值低于 10⁻⁹ m/s 且实际推力绝对值低于 10⁻⁹ N，模型保留最后一次读数并暂停时钟。再次给出非零请求即可继续。`Reset` 则清空全部运动状态和待执行命令。菜单暂停期间不调用 `Tick`。

## 如何核对结果

工具覆盖正负推力、输入限幅、非有限数值、初始静止、单拍脉冲、反向制动、撤力滑行、稳态速度、休眠唤醒与重置。以 +6 N 持续一个采样周期为例，电机响应结束、车速降至接近零时，总位移应接近 `6 × 0.02 / 0.8 = 0.15 m`。这个检查能发现初始延迟内误判静止、漏掉短促推力的问题。

另一组试验向两章输入同一段 600 步推力序列，每步核对位置、速度、采样推力、延迟推力和实际推力。同时用独立的四阶 Runge–Kutta 方法，以 0.5 ms 子步积分电机、速度和位置，检查每步的物理读数。第四章实现与第三章共用电机，因此两章结果一致只说明接口衔接正确，单独的积分结果用于检查数值计算。
