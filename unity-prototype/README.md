# ControlLab Unity · 从手动推车到自动平衡

[**0.12.4 正式版**](https://github.com/Herd1s/Control_study/releases/tag/unity-v0.12.4) · Unity **6000.5.7f1** · Windows x64

安装时默认创建桌面快捷方式，点击「完成」后自动启动 ControlLab。两个选项都可以取消。软件内置 Python 环境和编辑器，安装后可以离线练习。

先用手拖住车接杆，再收起杆，试一试多大的推力能让车稳定行驶。学会这件事，就可以把自己调推力的办法写成 Python，依次练习跟踪速度、定点停车和倒立摆平衡。

[课程指南](Documentation/COURSE_GUIDE.md)提供一分钟体验、七章实验、零基础 Python 练习和带课安排。各版本的运行范围与检查方法见[验证记录](VALIDATION.md)。

## 进入实验

- 首次从源码运行，请先用 [Build-Windows.cmd](Build-Windows.cmd) 生成 Windows 版，再双击 [Start-Prototype.cmd](Start-Prototype.cmd) 启动。
- 已发布的安装包见 [GitHub Releases](https://github.com/Herd1s/Control_study/releases)。请核对版本号，旧版可能缺少下面的课程和引导。

学生电脑无需安装 Unity Editor、Python、Node.js 或 .NET SDK。软件内的代码编辑器需要 Microsoft Edge WebView2 Runtime。已安装时直接复用，缺失时安装器需联网补齐。Monaco、Pyodide 和 Python 标准库随软件提供，日常实验可离线使用。

第一次打开可以给车取名、选颜色、贴照片或涂鸦。也可以直接完成装扮，看小车从画面左侧驶到中央。随时点击顶部的关卡名称，就能打开课程菜单自由选课。

![七关可选，第八关强化学习筹备中](Documentation/chapter8-preview.png)

| 课程 | 你可以控制什么 | 从画面里找什么 |
| --- | --- | --- |
| 1 · 感受平衡 | 鼠标拖动车身 | 杆开始倾斜后，车要往哪里追 |
| 2 · 认识运动 | 继续拖车，改变方向和快慢 | 位置、速度和杆倾角怎样同时变化 |
| 3 · 推力与速度 | 手动选择期望推力 N | 实际推力与车速何时方向相反 |
| 4 · 速度 PID | 滑块选速度目标，Python 计算推力 | 调整目标后，实际速度怎样跟上 |
| 5 · 控制位置 | 滑块选停车点，Python 计算推力 | 到站时速度是否也接近零 |
| 6 · 让杆站稳 | 滑块选起始倾角，Python 计算推力 | 怎样同时让杆竖直、让车回中 |
| 7 · LQR 状态反馈 | 选择权重方案，调整起始倾角 | 回正快慢、移车距离和推力怎样变化 |

## 如何点亮七关

[观看从第一关到第二关的动画](Documentation/first-to-second.mp4)

第一关只要拖动车身，让小车实际移动至少 4 厘米，再松手就能通过。杆倒下也算。第一次通过时会短暂显示提示，随后进入第二关。想多玩一会儿，就点「继续练习」或直接再抓住小车。以后回到第一关时不会自动换课。

![第一关达成后可以选择继续练习](Documentation/journey-clear.png)

跟着提示进入第二关时，小车静止、杆竖直。再拖动车身至少 4 厘米，看图上的位置、速度和倾角，松手就会记下完成情况。若通过菜单在第一关和第二关之间来回切换，则可以接着观察同一次运动。

![第二关从静止开始观察运动](Documentation/journey-second.png)

| 关卡 | 怎样点亮 |
| --- | --- |
| 第 3 关 | 手动调节推力，让车明显动起来，再撤力滑行或反向施力。只点「看演示」不会点亮 |
| 第 4 关 | 选一个非零目标速度，如 +1 m/s，让车稳定跟上至少半秒 |
| 第 5 关 | 选一个偏离中央的目标位置，如 −1 m，让车在目标附近停稳至少半秒 |
| 第 6 关 | 让杆保持平衡，完成 10 秒实验 |
| 第 7 关 | 运行自己的 LQR 程序，让杆保持平衡 10 秒 |

**第 2～6 关完成后，「下一关」会亮起。** 可以继续在本关观察，想换课时再点。即使还没点亮，也可以随时点「下一关」。第 7 关可点「回顾课程」。七关都点亮后，这个按钮显示「全部通关」。

点击顶部关卡名称打开课程菜单时，实验暂停，面板轻轻上移并淡入。关闭后继续同一轮。切到另一种控制实验时，画面淡入新场景，运动从初态开始。

## 第 3 章　用推力改变速度

先把滑块拖到 **+0.8 N** 并按住。电机推力逐渐接近指令，小车向右加速，速度最终接近 **+1 m/s**。视角跟着车走，车轮转动，轨道刻度向后经过，可以一直观察到速度稳定。

滑块范围为 −6 到 +6 N，右正左负。选中后可用方向键每次微调 0.1 N。橙色箭头表示**电机实际推力**，蓝色箭头表示**实际速度**。两支箭头的单位不同，主要比较方向和各自的变化，准确数值看上方读数。

### 看一遍，再试着接手

点「看演示」可以从静止开始观察 10 秒。软件按下表改变推力指令，车轮、轨道和两支箭头都由与手动实验相同的模型驱动。老师也可以播放[0.8.0 第三章教学录像](Documentation/force-in-motion.mp4)。下方两幅推力截图也来自 0.8.0。

| 仿真时间 | 推力指令 | 观察重点 |
| --- | --- | --- |
| 0～3 秒 | +1.6 N | 向右起步，蓝色速度箭头逐渐变长 |
| 3～6 秒 | −0.8 N | 橙色箭头调头，车先减速再向左行驶 |
| 6～10 秒 | 0 N | 撤力后车继续滑行，速度逐渐减小 |

演示满 10 秒自动结束，剩余的运动会在阻力作用下继续衰减。拖动滑块可以在任何一段接手，不必等它播完。点「撤力」或「结束演示」会结束自动控制并将指令归零。点「重置」会结束演示并让小车回到静止初态。打开课程菜单时，演示计时和运动一起暂停，关闭后继续。

### 撤力后，车还在走

松手后，推力指令立即归零，滑块用约 0.32 秒回到中央。途中再次抓住可以直接接手。方向键微调可保持推力，点「撤力」或按 Esc 归零。电机出力逐渐减小，小车继续滑行，阻力让它慢慢减速。如果要从静止重新开始，点「重置」即可清除运动和电机状态。

![0.8.0 教学截图，撤力后车仍向前滑行](Documentation/force-coasting.png)

### 反向推，哪支箭头先调头？

再次让车向右行驶，再把滑块调到 −0.8 N。橙色箭头先向左，蓝色箭头仍朝右。继续保持反向推力，小车会减速、停下，再向左加速。画面里的引导语会随滑行、反推和接近匀速等状态变化。

![0.8.0 教学截图，推力向左时速度仍向右](Documentation/force-braking.png)

第 3～5 章使用相同的 1 kg 小车，阻力大小为 0.8 乘以速率，方向与速度相反。向右行驶 1 m/s 时，约需 +0.8 N 的推力抵消阻力。第四关把 Python 返回的推力直接送入延迟队列。第三关的手动滑块、第五至七关的实验仍保留 ±6 N 范围。各关共用 40 ms 指令延迟和 120 ms 电机时间常数。两个时间量分别描述指令传到电机要等多久、出力跟上指令有多快。详见[电机与阻力模型](Documentation/PID_MOTOR_MODEL.md)。

## 第 4 章　让 Python 接手推力滑块

[第三关回中实录](Documentation/spring-slider.mp4) · [第四关读写](Documentation/speed-entry-intro.png) · [固定推力](Documentation/speed-entry-constant.png) · [比例反馈](Documentation/speed-entry-p.png)

**每份存档第一次进入第 4～7 关时，都从这一关的第一节开始。** 升级时保留主草稿和原有练习。之后可恢复上次浏览的小节。没有书签或关闭进度恢复时，从第一节开始。打开页面不会自动运行代码。

第四关从读写参数和固定推力开始。点 P、PI 或 PID 时，先看上一个办法遇到了什么问题。拖动系数，用同一组示例读数试算，再点「试写」到 Python 里验证。滑块仅用于试算，重进推导页会恢复示例值。四份练习与主控制器草稿分开保存。

点「合成公式」查看三项推力与 Python 返回值的对应关系。点其中一项可以回看推导。「我的代码」里的「PID 公式」也能直接进入汇总页。

点「看曲线」，把 Kp 从 4 拖到 10。蓝色车速曲线立即重算，橙色虚线是目标 1 m/s，灰色虚线保留了默认参数的结果。即使暂停或播到结尾，拖动也会生效。点「重置」恢复默认参数并回到第 0 秒。预览使用内置 PID，不会改写自己的 Python 代码。[看调参效果](Documentation/speed-curve-kp10.png)

[比例推导](Documentation/speed-why-p.png) · [积分推导](Documentation/speed-why-i.png) · [微分推导](Documentation/speed-why-d.png) · [三项合成推力](Documentation/speed-pid-sum.png)

[读写与参数](Documentation/speed-entry-intro.png) · [我的代码与小节导航](Documentation/chapter4-free.png)

第三章用手决定推力，第四章让函数每隔 0.02 秒决定一次。此时滑块选择的是 **−1.5 到 +1.5 m/s 的目标速度**。橙色箭头和电机推力读数仍显示实际出力。下方曲线比较目标速度与实际速度。

选「恒力」，试着读下面的完整函数。

```python
def control(target, actual, dt):
    return 0.8
```

点「运行」，等车速接近 +1 m/s，再把目标改到 −1 m/s。由于代码一直要求向右推，车还会继续向右。接着点「P」，运行比例控制。下面用 4.0 直接写出同样的计算。

```python
def control(target, actual, dt):
    error = target - actual
    return 4.0 * error
```

第四关的恒力练习、PID 示例和对比预设都不限制推力。可以试试 `return 1000`，在「推力曲线」中看电机逐渐跟上 1000 N 的指令。旧版中完全未改的内置示例会自动更新。改写过的草稿原样保留，若代码中有 `max(-6.0, min(6.0, force))`，它仍会自行限制推力。

现在代码会根据速度差调整推力。先观察比例控制留下的误差，再看 PI 如何补偿、D 如何减缓变化。「我的代码」中可以试跑[完整速度 PID](Web/PidLesson/public/default_pid.py)。默认 `kp=4`、`ki=2`、`kd=0.1`。在同一目标下试试 `kp=30`、`ki=kd=0`，放大曲线观察延迟对振荡的影响。

想直接看振荡，可以在「我的代码」点「对比」，试跑纯 P 的 4、10 和 30。小车上方的橙色刻度代表目标速度，蓝箭头是实际速度。切到「推力曲线」，比较控制器要求的推力和电机实际给的推力。

## 第 5 章　让车停在标记处

从「读写」拖动车的位置，观察误差变号。先运行只按距离推车的例子，再把距离换成目标速度，用速度差算推力。最后把内环升级为第四关的 PID。看看[为什么还没到站就要刹车](Documentation/chapter5-inner.png)。

用「对比」试跑内环 10 和 30，外环都取 1。点「位置曲线」或「速度曲线」切换同一段记录。速度图的橙线表示零速。想看到明显的往返移动，试试内环 10、外环 10。[为什么增益高了却看不到振荡？](Documentation/GAIN_ANALYSIS.md)

滑块选 **−1.5 到 +1.5 m 的目标位置**。轨道上的蓝色标记指向停车点。橙色箭头是实际电机推力。下方图表中，橙线代表目标位置，蓝线代表实际位置。

[位置示例](Web/PidLesson/public/default_position.py)先用位置误差产生目标速度，再用第四章的速度 PID 算出推力。默认 `kp_position=1`，期望速度限制为 ±1 m/s。越靠近停车点，期望速度越小。

试着在行驶中把停车点移到另一侧，留意反推和改变行驶方向之间隔了多久。位置接近目标、速度也接近零，才算停稳。小车抵达 ±2.4 m 的轨道边界时，本次实验结束。

## 第 6 章　让杆站稳

按「读写 → 角度 → 阻尼 → 回中」试一遍。试写角度 P、角度 PD，最后加入位置 PD。点[总结](Documentation/chapter6-sum.png)推一推倾角滑块，比较两组力相加或抵消的时刻。

「对比」提供从 +5° 开始的两次实验，角速度阻尼分别为 15 和 5。可以在「角度曲线」和「位置曲线」之间切换，检查杆能否站稳、小车能否回到中央。

滑块调整**下一次运行的起始倾角**，范围 −10° 到 +10°，默认 +5°。杆的目标始终为竖直 0°，小车的位置目标固定为中央 0 m。运行中移动滑块不会改变当前这一局的杆角度。

[平衡示例](Web/PidLesson/public/default_balance.py)使用角度 PD 和较慢的位置、速度反馈，积分项为零。角度项帮助接住倾斜的杆，角速度项帮助控制摆动，位置反馈让小车逐渐回到中央。先比较 +5° 和 −5°，看橙色推力箭头如何换向。再只减小 `kd_angle`，观察杆往返摆动的变化。

小车质量 1 kg，杆质量 0.1 kg，杆长 1 m。向右倾为正。界面显示度，Python 接收弧度。第 6、7 关中，杆偏离竖直达到 24° 后仍会[继续摆动](Documentation/balance-swing.png)。小车到达轨道端点（±2.4 m）或运行满 10 秒时结束。全程保持倾角绝对值小于 24° 并运行满 10 秒才能通过平衡挑战。模型详见 [BalanceCheck](Tools/BalanceCheck/README.md)。

## 第 7 章　LQR 状态反馈

从「目标」开始，让用力翻倍，观察代价怎样变。再看七个状态，切换[三种代价权重](Documentation/chapter7-weights.png)，通过[首拍推力](Documentation/chapter7-feedback.png)理解反馈公式。最后在代码的 `preset` 行选择一组增益试跑。

选同一个起始倾角，用「对比」比较第六关的控制器和三组 LQR 权重。观察哪组回正更快、哪组移车更少。详见[第七关实验说明](Documentation/LQR_LESSON.md)。

## 第 8 章　强化学习（筹备中）

[课程目录](Documentation/chapter8-preview.png)预留了一个不可点击的第八格，不会增加通关所需的徽章。当前没有训练、模型下载或执行策略的入口。

## 编程章节共用的操作

| 章节 | 函数入口 | 参数含义 |
| --- | --- | --- |
| 4 | `control(target, actual, dt)` | 目标速度、实际速度，均为 m/s |
| 5 | `control(target, position, velocity, dt)` | 目标位置 m、当前位置 m、速度 m/s |
| 6 | `control(target, position, velocity, angle, angular_velocity, dt)` | 目标位置 m、位置 m、速度 m/s、倾角 rad、角速度 rad/s |
| 7 | `control(target, position, velocity, angle, angular_velocity, applied_force, pending_force_0, pending_force_1, dt)` | 在第六关的基础上，多读电机实际推力和队列里的两次推力指令，单位均为 N。返回推力 N |

`dt` 为仿真时间间隔，单位为秒。函数每次返回一个有限的数值，单位为牛顿。程序自动重复调用。语法错误、返回值无效或运行超时会显示提示，修改代码后可以重新运行。

| 操作 | 结果 |
| --- | --- |
| 运行／重新运行 | 保存代码，从初态重新执行，清空旧曲线、电机队列和 Python 全局变量 |
| 修改尚未运行 | 原程序仍在控制小车。点「重新运行」或按 Ctrl+Enter 才会应用编辑内容 |
| 对比 | 用内置参数从静止试跑，第四关目标 +1 m/s、第五关 +1 m、第六关起始 +5°。试跑保留草稿，不发过关标记 |
| 运行草稿 | 在当前滑块设置下执行编辑器里的代码，恢复正常过关判定 |
| 停止 | 暂停仿真并留住最后一帧，便于观察。第三章的「撤力」则让仿真继续运行 |
| 重置 | 清除运动与曲线，保留代码、目标或起始倾角 |
| 放大曲线／还原曲线 | 在最近 2 秒和 10 秒之间切换，纵轴自适应，暂停后也可用 |
| 恢复示例 | 用当前章的默认代码替换草稿，等待你点「运行」 |
| 设置、选课或换肤 | 暂停当前实验，返回后继续 |
| 切换课程 | 保存当前草稿，载入所选课程的模型和独立草稿 |

## 装扮与进度

从「装扮小车」或「设置 → 我的小车」进入外观编辑，点「保存并返回课程」回到原来的实验。照片和涂鸦分层保存，改车色不必重画。可参考[历史装扮首页](Documentation/studio.png)和[历史照片与涂鸦示例](Documentation/studio-example.png)。

「设置 → 学习 → 下次继续上次进度」默认开启。关闭后，下次从首页进入，已有记录和外观仍保留。当前使用 **v6 学习记录**，可读取 v1～v5 旧记录。资料默认保存在当前用户的 `AppData/LocalLow/ControlLab/ControlLab Unity/garage` 目录。

| 文件 | 内容 |
| --- | --- |
| `app-preferences.json` | 是否自动继续学习 |
| `learning-progress.json` | 当前章节和相关讲解状态 |
| `lesson-badges.json` | 已点亮的关卡，独立于当前章节和代码草稿 |
| `cart-profile.json` | 名字、车色、照片和涂鸦 |
| `pid-controller.py` | 第 4 章速度 PID 草稿 |
| `*-practice-*.py` | 第 4～7 章分别有 4、3、3、1 份练习。文件名前缀分别为 pid、position、balance、lqr |
| `*-practice-started.txt`、`*-practice-page.txt` | 每关独立保存首节访问记录和上次所选小节 |
| `position-controller.py` | 第 5 章位置控制草稿 |
| `balance-controller.py` | 第 6 章平衡控制草稿 |
| `lqr-controller.py` | 第 7 章 LQR 草稿 |

每份代码用 UTF-8 保存，上限为 64 KiB。切课和正常退出前会向编辑器读取最后的修改。重新打开时，代码等待你主动运行。小车不会恢复退出瞬间的运动。第三章从 0 N 开始，第四章速度目标为 1 m/s，第五章位置目标为 1 m，第六章起始倾角为 5°，曲线默认显示 10 秒。

### 共用一台教学电脑

默认按 Windows 用户分开保存。多人共用同一个 Windows 账号时，可以为每位学员指定不同的存档目录。在本工程目录打开 PowerShell，将下面的 `01` 换成各自的学号。下次使用同一个学号，就能找回自己的练习。

```powershell
& (.\Start-Prototype.ps1 -PathOnly) --profile-directory "$env:LOCALAPPDATA\ControlLab\Learners\01"
```

## 软件更新与发布

进入「设置 → 软件更新 → 检查更新」，软件会查询 [Herd1s/Control_study](https://github.com/Herd1s/Control_study) 的公开 Unity Release。找到新版后可下载安装，软件会核对大小和 SHA-256。学生无需登录 GitHub。

从 0.12.3 更新到 0.12.4，点击「下载更新 → 安装并重新打开」。重启后可在「软件更新」页确认版本号，并在当前用户桌面找到「ControlLab Unity」快捷方式。生成与发布流程见 [Windows 安装与发布](Packaging/Windows/README.md)。

## 用 Unity 和 VS Code 开发

用 VS Code 打开 [ControlLab.code-workspace](../ControlLab.code-workspace) 或本目录。用 [Open-Unity.cmd](Open-Unity.cmd) 打开 Unity 6000.5.7f1。新机器需要在 Unity Hub 激活适用许可证。前 3 章可在 Editor 内预览，第 4～7 章的嵌入式 Python 编辑器在 Windows Player 中运行。

| 文件或目录 | 职责 |
| --- | --- |
| `LessonCatalog.cs`、`LessonOneExperience.Chapters.cs` | 七章目录、关卡切换与面板动效 |
| `LessonOneExperience.Journey.cs` | 记录练习目标、显示第一关提示和下一关入口 |
| `LessonOneExperience.Speed.cs`、`SpeedControlPanel.cs` | 手动推力、跟随视角、滑块、引导语和两支箭头 |
| `VelocityCartModel.cs`、`PidVelocityModel.cs` | 手动施力和速度 PID 共用的小车、电机与延迟模型 |
| `LessonOneExperience.Pid.cs`、`PidLessonPanel.cs` | 第 4～7 章 Python 通信、推力显示、读数与曲线 |
| `PositionControlModel.cs`、`BalanceModel.cs` | 有限轨道位置控制和倒立摆耦合动力学 |
| `LearningProgressStore.cs`、`PidDraftStore.cs` | 学习记录迁移与按章保存草稿 |
| `LessonBadgesStore.cs` | 单独保存与读取关卡点亮记录 |
| `Web/PidLesson/src/main.js`、`Web/PidLesson/public/python.worker.mjs` | Monaco、离线 Pyodide、编辑与执行 |
| `Web/PidLesson/public/default_*.py` | 三章默认控制器 |
| `Tools/VelocityCheck`、`Tools/PositionCheck`、`Tools/BalanceCheck` | 手动推力、位置和平衡模型检查 |

上表的 C# 文件位于 [Assets/ControlLab/Scripts](Assets/ControlLab/Scripts)。第三章在相邻物理采样之间插值绘制小车和滚动轨道，实际读数、箭头方向和控制输入使用原始模型值。电脑速度会影响仿真用时，模型里的指令延迟仍按固定控制步计算。

修改网页或默认 Python 后，先从本工程目录重新构建[离线编辑器](Web/PidLesson/README.md)。

```powershell
Set-Location .\Web\PidLesson
npm ci
npm run build
Set-Location ..\..
```

若修改原生宿主，还需运行 `Tools/WebViewHost/Build-WebViewHost.ps1`，并安装 Visual Studio C++ 工具。源码检查、Windows 构建和打包可在工程目录中依次执行。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Source.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Windows.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Installer.ps1 -SkipPlayerBuild
```

打包前退出正在运行的本地 Player。打包需要 Inno Setup 6，产物按版本写入 `Builds/Releases` 下的对应目录。本地脚本不会自动发布。提交源码时应保留 Unity 的 `.meta`、网页依赖锁文件、离线资源和许可。Git 忽略 `Library`、`Builds`、`Logs` 和依赖缓存。

## 后续课程

本版开放第 1～7 章。奖励设计、策略搜索和强化学习训练留在后续规划中。`Tools/BalanceCheck/Deferred` 中的研究代码不打包进软件。二维教学模型尚未按 TITA 实机标定。后续如何衔接 PPO、Isaac Lab 与 TITA，见[课程指南](Documentation/COURSE_GUIDE.md)。

供对照的历史界面有 [0.6.0 速度 PID](Documentation/chapter-four-motor.png)、[0.7.0 位置控制](Documentation/chapter-five.png)和 [0.7.0 倒立摆平衡](Documentation/chapter-six.png)。
