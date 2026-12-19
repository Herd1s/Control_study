# 倒立摆控制与策略学习：独立检查

此工具默认检查第六、七关共用的 `BalanceModel.cs`，可以在 Unity 引擎之外独立运行。未来 CEM 研究代码保留在 `Deferred/PolicySearchTrainer.cs`，不打包进本轮软件。在 `unity-prototype` 下执行以下命令。

```powershell
dotnet run --project Tools/BalanceCheck/BalanceCheck.csproj --configuration Release
python Tools/BalanceCheck/crosscheck.py
```

需要 .NET 9；Python 交叉检查仅用标准库。默认报告为 `Logs/Verification/balance-check/result.json` 和 `python-crosscheck.json`。这些检查是数值与算法证据，不能替代 Windows 界面验收。

## 同一个平衡环境

第六章使用、未来研究暂复用的被控对象：质量 1 kg 的小车，质量 0.1 kg、总长 1 m 的均匀杆；重力 9.8 m/s²，车体线性阻力 0.8 N·s/m。杆从竖直向右偏时角度为正，单位 rad。控制器每 20 ms 返回期望推力，先限幅为 ±6 N，经过两个采样周期共 40 ms 的命令延迟，再经过时间常数 120 ms 的电机出力过程。

电机在一拍内采用精确指数响应；四个机械状态用 RK4、每拍四个 5 ms 子步联合积分。这里的“精确”只指电机的指数响应，机械方程仍有数值截断误差。独立检查另用质量矩阵求解机械加速度、对五个状态全部执行 0.2 ms RK4，各自通过相同反馈律闭环，比较 10 秒轨迹，最大状态差为 **3.62×10⁻⁷**。

模型默认初始角为 0.04 rad，软件界面默认从 +5° 开始。第六、七关每 20 ms 判断一次。倾角达到 ±24° 时记录 `LostBalance`，保留连续角度、电机队列和曲线，杆可以继续旋转。车到达 ±2.4 m 时记为 `Terminated`，满 10 秒时记为 `Truncated`。只有全程保持在 ±24° 以内且跑满 10 秒才满足 `BalancedForEpisode`。重置会清除这一轮的失衡记录。

完整动力学状态包括 `X, V, Theta, Omega, AppliedForce, PendingForce0, PendingForce1`；其中两个 Pending 值按从旧到新排列。`Time` 是回合计时上下文。手拖课程的辅助力更大，也没有同样的电机链路，因此不把这里叫作标准 Gymnasium CartPole 或手拖模型的完全相同环境。

默认参考控制器是慢位置反馈加快角度 PD：

```python
force = 3.3 * (position - target) + 7.0 * velocity
force += 34.0 * angle + 15.0 * angular_velocity
force = max(-6.0, min(6.0, force))
```

这里的正位置项是倒立摆反馈关系，不能照搬到无杆小车；控制器会先移动底座使杆向目标方向倾斜，再接住它。默认没有积分项，应明确称 PD 或 PID 中 I=0 的起步版本。六种正负位置/角度初态均存活 10 秒，末位置误差小于 0.003 m。`crosscheck.py` 执行实际 `default_balance.py`，在这六条 C# 轨迹的 **3,000 个输入**上逐一核对输出，最大推力差约 **1.78×10⁻¹⁵ N**。

默认 **18 项模型检查通过**，其中包括正负两个方向的角度 P、零推力摆过最低点、失衡后回到竖直附近和重置。另完成 3,000 个实际 Python 指令的交叉核对。默认报告的 `scope` 为 `chapter-six-model`，不包含未来学习算法的成绩。

另外单独检查软件实际提供的 **5° 默认起始角及 ±10° 滑块端点**。这里由实际 Python 示例逐拍计算推力，通过 JSON 行送入真实 C# 模型；三个回合共 1,500 步均完整运行 10 秒。5° 初态的最大角度约 5.52°、最大位移约 0.268 m；±10° 初态会先摆到约 16.56°、位移约 0.753 m 后恢复。三个终点位置误差均小于 0.001 m、速度小于 0.006 m/s。它们是对当前界面初态的补充检查，不把端点初态等同于整个过程中角度不超过 10°。

```powershell
dotnet build Tools/BalanceCheck/UiAngles/UiAngles.csproj --configuration Release
python Tools/BalanceCheck/UiAngles/check.py
```

补充报告为 `Logs/Verification/balance-ui-angles/result.json`，独立于前述 18 项与 3,000 输入交叉检查。

## 后续研究：奖励与策略搜索（本轮不交付）

以下策略搜索仅供后续研究。可用下面的命令独立复跑。

```powershell
dotnet run --project Tools/BalanceCheck/BalanceCheck.csproj --configuration Release -- --include-research
```

研究报告写入 `Logs/Verification/balance-research-check/result.json`，`scope=deferred-research-not-shipped`，不覆盖当前第六章验收。

每一个已执行的仿真步奖励为：

```text
1 − angleWeight × (theta / angleLimit)²
  − positionWeight × (x / positionLimit)²
  − actionWeight × (commandedForce / 6)²
```

默认权重为 `1、0.25、0.02`。动作惩罚使用当前限幅后的请求值，单位力已经归一化；它不是电能或真实电池耗电。回合回报是逐步求和，最高 500 分；倒下后不再虚构奖励，也不添加额外的终止奖励。负回报是允许的。训练开始时复制奖励权重，因此界面中的后续编辑不会偷偷改变同一次训练的目标。

采用 **CEM（交叉熵策略搜索）**，属于基于回合奖励的直接策略搜索；它不等于 PPO 或深度神经网络训练。算法概念可参见 [PMLR 的交叉熵控制研究](https://proceedings.mlr.press/v28/goschin13.html)。本实现的具体取值与执行过程如下：

- 策略输入为七个归一化状态：`[x/2.4, v/2, theta/0.2, omega/2, F/6, oldPending/6, newPending/6]`，输出 `6 × tanh(weights · state)`，连续推力始终在 ±6 N 内。
- 从七个零均值参数的对称高斯分布开始。初始标准差 `[1,1,3,4,1,1,1]` 只是搜索尺度，没有植入参考 PD 参数或预训练结果。
- 每代真实评估 32 个候选，每个候选运行四个固定训练初态，按训练平均回报选前八个。分布均值和标准差采用 `0.3 × 旧 + 0.7 × 精英统计`，标准差不低于 0.06；参数限制在 [-20,20]。把目前训练最优者放入下一代候选，最初该候选为全零策略。
- 四个独立验证初态只用于报告。它们不参与精英排序、最优选择、分布更新，也不消耗参数搜索随机数。工具把验证初态临时换成更困难的配置，确认评估结果改变但训练所得参数完全不变。
- 默认 30 代，共 3,968 个真实回合（初始 8 个；每代 32×4 个训练与 4 个验证），约 170 万仿真步。自己的固定 PRNG 使同种子可重复；分帧预算或暂停不改变搜索结果。
- `Advance(budget)` 每次最多执行 2,000 个真实仿真步；当前测试主机最大调用耗时约 3 ms。Unity 应每帧调用一次并允许暂停，不应在 UI 线程一口气跑完整训练。

五个搜索随机种子 `42,1,123,7,99` 的零策略验证平均存活 0.70 秒、回报约 27.37；经过 30 代后全部在这四个独立初态达到 10 秒，回报约 499.15～499.26。它只说明这个固定教学环境与所列初态上的结果，不能推断任意扰动或实体机器人都稳定。曲线来自每次实际回合测量，验证回报允许暂时回落。

## 生命周期与快照

`Reset(reward, seed, maxGenerations)` 清除历史、恢复零策略并冻结新奖励；`Start/Resume` 开始，`Pause/Stop` 保留当前候选、回合、随机数和电机队列。完成后 `IsComplete=true`，再按 Start 不会自动新开训练。

`BestWeights` 是训练当前找到的最优策略，可能尚未完成独立验证。保存或展示验证指标时，必须使用 **`EvaluatedWeights` + `EvaluatedGeneration` + `EvaluationReturn` + `EvaluationSeconds`**；其训练回报使用最后一个 `History` 点的 `TrainingReturn`。这组值只在完整验证结束后一起更新，不能拿最新候选配旧验证分数。数组返回副本，不可通过 UI 意外修改训练器。

未来研究模式保留失衡时结束采样的规则。**31 项检查通过**，其中包括当前 18 项模型检查，再加多种子学习、预算/暂停确定性、奖励冻结、无验证数据泄漏及评估快照一致性。第八关仍处于筹备阶段。报告记录源文件哈希。

所有物理参数都是教学假设，尚未按 TITA 实机标定。
