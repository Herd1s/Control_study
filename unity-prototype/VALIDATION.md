# ControlLab Unity 验证记录

当前版本为 **0.12.4**。七关可以自由选择，第 8 关为强化学习预留。

## 0.12.4　桌面快捷方式与安装后启动

使用 Unity 6000.5.7f1 完整构建 Windows x64 版。便携包的 182 个文件与构建目录一致，25 个离线资源符合清单。更新器的 46 项自动检查通过。

在 Windows 隔离测试中，安装向导的「创建桌面快捷方式」和「安装完成后启动软件」均默认勾选。保持默认设置，点击完成后启动一次。取消两项后，桌面没有新增快捷方式，程序没有自行启动。随后静默覆盖安装仍保留了不创建快捷方式的选择。

用 0.12.3 的更新参数在本地覆盖安装，未额外指定快捷方式选项。升级后当前用户桌面的快捷方式指向新版程序，工作目录为安装目录。软件仅重启一次并沿用原学习档案。卸载后测试快捷方式已清理。以上安装与卸载检查共 50 项通过。

## 0.12.3　程序与安装器图标

使用 Unity 6000.5.7f1 完整构建 Windows x64 Player。将安装包中的 10 种图标尺寸与源 ICO 逐一比对，并用 Windows 原生接口从新程序读取 16、32、48 和 256 像素图标，均显示蓝底小车与橙色摆锤。

便携包的 182 个文件与构建目录逐一核对，25 个离线编辑器资源符合清单。全新安装后，第四关的图标、Python 环境和代码编辑器均正常加载。使用安装目录中的 Pyodide 运行恒力、速度 PID、位置、平衡和 LQR 五组示例，返回推力符合预期。更新器的 46 项自动检查通过。

从 0.12.2 本地覆盖安装至 0.12.3 后，课程页、设置页和软件更新页的原字母 C 均换成新图标。全新安装、覆盖升级、资料保留与卸载合计 46 项检查通过。测试机已安装 WebView2。

## 0.12.2　简化顶部导航

第 3～7 关共用的顶部导航已移除「讲解」和配套弹窗。用已点亮第 4 关的临时档案在 Windows 预览中核对了[常规窗口](Documentation/navigation-0.12.2-1184.png)和[紧凑窗口](Documentation/navigation-0.12.2-800.png)。关卡选择和「下一关」均可用，间距分别为 14 和 11 像素。右侧「读写」页完整显示 `target`、`actual`、`dt`、`return`。

## 0.12.1　杆倒下后继续观察

[角度 P 运行到 −178.84°](Documentation/balance-swing.png) · [零推力下的完整曲线](Documentation/balance-swing-zero.png) · [验证数据](Documentation/verification-summary-v0.12.1.json)

- 在第六、七关的共用模型中，达到 ±24° 后仍继续计算电机、角度和位置。第六关默认角度 P 从 +5° 开始，第 52 步达到 −24.43°，第 62 步达到 −30.48°。最终因小车到达轨道端点而在 2.10 秒停止。反向起点也通过了检查。
- 两轮 Windows 测试都使用隔离桌面和临时档案，在第六关通过真实 WebView2 运行角度 P 和零推力，测试进程为截图使用软件渲染。零推力运行满 10 秒，共 500 步，曲线包含起点在内的 501 个样本。两个实验均未发放徽章。再次运行会重新计时并清除上一轮的失衡标记。
- [模型检查](Tools/BalanceCheck/Checks.cs)通过 18 项。实际 Python 控制器通过 3,000 个指令对照和 1,500 步界面初始角测试。双 PD 与三组 LQR 在 ±5°、±8° 的 16 次模型回放中均满足全程平衡条件。
- 在 Windows 第七关打开「我的代码」，从 +5° 运行默认 LQR，完成 500 步后杆的角度为 −0.000423°。全程未失衡，显示「站稳 10 秒」，仅第七关徽章点亮，重跑按钮正常恢复。

## 0.12.0　从第一节开始的编程课

[第 5 关双环](Documentation/chapter5-inner.png) · [第 6 关合力](Documentation/chapter6-sum.png) · [第 7 关权重](Documentation/chapter7-weights.png) · [课程目录](Documentation/chapter8-preview.png) · [检查数据](Documentation/verification-summary-v0.12.0.json)

- **第一次打开每一关。** 新旧档案进入第 4～7 关，先看到这一关的第一节。看过后可自由选小节，也能直接打开「我的代码」。开启进度恢复后，返回时读上次的书签。课程页不会自动运行代码。第 8 关标为筹备中，不参与通关计数。
- **个人进度。** [存储检查](Tools/PidStorageCheck/Program.cs)通过 352 项。最终 Windows 预览使用临时档案和隔离桌面，完成 9 次启动。4 次使用默认渲染，检查第 4 关新旧档案首屏与续学。另 5 次给 WebView2 开启软件渲染以截图，逐页进入第 5～7 关并运行练习，复核旧恒力代码和第 5 关重启后的书签。主草稿均保留。
- **课程与代码。** 无头 Chrome 使用模拟 Unity 通信、真实 Monaco 和离线 Pyodide。10 组共 1,181 项检查通过，覆盖 11 份独立练习、4 份主示例和 4 份恢复稿。35 页分别在 322×399、402×498、610×649 和 1007×897 的编辑区检查，另测 16 组临界尺寸。速度模型通过 2,107 个采样检查。
- **仿真。** [控制器回放](Tools/LqrCheck/Program.cs)从 ±5° 和 ±8° 启动，双 PD 与三组 LQR 共 16 次都坚持了 10 秒。三组 LQR 在结束时均满足距中央 5 cm 以内、倾角 1° 以内。课程目录在 800×600、1184×808 两档分别通过 13 项检查。
- **Windows 连跑。** 早期隔离测试中，WebView2 的 GPU 子进程退出触发了编辑器错误 0x80004005。宿主现在让 [WebView2 自行重建 GPU 子进程](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-related-events#the-gpu-process-has-exited-unexpectedly)。修正后使用默认渲染，在 800×600 的带检测代码的 Player 副本上再跑七关。测试记录到 GPU 子进程退出，程序继续执行，84 项检查通过。GPU 退出的底层原因仍未确定。
- **交付范围。** 本地预览复用 0.11.1 的 Unity Player，重新编译 32 份运行时 C# 和原生 WebView2 插件，核对 25 份离线资源及 182 个预览文件。未通过 Unity Editor 重新导入工程或生成安装包。

## 0.11.7　第四关滑块实时重算车速

[Kp 为 10](Documentation/speed-curve-kp10.png) · [纯 P 为 30](Documentation/speed-curve-p30.png) · [数值和界面检查记录](Documentation/verification-summary-v0.11.7.json)

[Windows 调整前](Documentation/speed-window-default.png) · [Windows 调整后](Documentation/speed-window-kp10.png)。为捕获完整的 WebView2 图层，截图复测仅对隔离测试进程启用软件渲染。

- 第四关的曲线使用固定目标 1 m/s 和内置速度 PID。每次调整都从静止重算 6 秒，保留当前的时间指针。灰色虚线表示默认参数。第六关保留自己的误差情景。
- [数值对照](Tools/check_pid_formula_model.py)直接编译 C# 的 `PidVelocityModel.cs`，与 JavaScript 分别计算 20 组参数。每组 301 个时刻，逐一核对速度、推力等 11 个量，共 66,220 项，实测最大绝对差为 0。
- [浏览器检查](Web/PidLesson/scripts/speed-curve-browser-check.cjs)使用模拟 Unity 通信的无头 Chrome，共 79 项通过。覆盖 18 种窗口尺寸、三项增益在鼠标松开前的重绘、时间轴终点、全零、振荡、重置、草稿和第四关与第六关之间的切换。
- 用临时学习档案在独立桌面启动 Windows Player，在真实 WebView2 中点击「看曲线」，给 Kp 滑块发送输入事件。Kp 从 4 调到 10 后，0.40 秒处的显示从 0.76 变为 1.31 m/s，主实验保持第 0 步，草稿未变。测试复用 Unity Player 和离线资源，没有生成安装包。

## 0.11.6　第四关边试算边写 PID

[积分推导](Documentation/speed-why-i.png) · [合成公式](Documentation/speed-pid-sum.png) · [验证数据与逐拍输出](Documentation/verification-summary-v0.11.6.json)

- 用真实 Monaco 和 Pyodide、模拟 Unity 通信，339 项浏览器检查全部通过。覆盖 18 种编辑区尺寸，其中 322×399、402×498、610×649 和 1007×897 各检查九个学习页面，另有 14 种尺寸检查推导页和公式页。
- 用固定目标 1 m/s 和预设车速序列运行内置 PID 练习。实测 23 拍的输出均与独立计算吻合。最后一拍 P、I、D 分别为 +0.40、+0.80、−0.50 N，合计 +0.70 N。此项验证控制器的计算，车速序列由测试提供。曲线模型另有 903 个采样点通过核对。
- 存储与本地 HTTP 检查 176 项通过。两份隔离的 Windows 学员档案共启动三次，分别显示读写、公式和积分推导。三次均停在第 0 步，主草稿、恒力练习和原小节记录逐字节保持不变。可用 `python -B Tools/check_speed_intro_windows.py --build-dir Builds/Windows-0.11.6 --reasoning` 复测。

- 在 800×600 的独立 Windows 测试副本上通过 Unity UI Toolkit 跑完七关，76 项检查全部通过。首次演练期间更新了课程指南的截图链接，触发了文件变更检查。定稿后从头复跑，确认源文件保持一致。

本地预览复用了 0.11.1 的 Windows Player，重新编译 32 份 C# 源文件，校验了 25 个离线资源。隔离启动测试使用的程序与可启动版本的 182 个文件逐一匹配。没有通过 Unity Editor 重新导入和构建，也没有制作安装包。

## 0.11.5　精简第四关读写页

删除了输出卡片下方的说明。核对 25 个离线资源，只有 HTML 和对应的两条样式有变化。无头 Chrome 在 402×498、610×649 和 1007×897 下均能完整显示参数与两个入口，点击「试写固定推力」后进入恒力练习。见[更新后的读写页](Documentation/speed-practice-intro.png)。本次复用 Windows Player 构建本地预览，未制作安装包。

## 0.11.4　每份学员存档首次打开第四关先进入「读写」

[本版检查数据](Documentation/verification-summary-v0.11.4.json) · [入门首屏](Documentation/speed-practice-intro.png) · [Windows 重启测试](Tools/check_speed_intro_windows.py)

第四关按当前存档记录是否已经显示过「入门」。升级前没有这项记录，已有代码或练习页的学员也会看到一次。只打开读写页不会变更原来的小节记录。学员主动点「我的代码」或选择小节时，才按进度设置更新位置。

| 独立存档 | 第一次进入 | 第二次进入 | 检查结果 |
| --- | --- | --- | --- |
| 无草稿、无小节 | 读写 | 我的代码 | 两个入口均可见，仿真时间保持为 0 |
| 有自写程序、恒力练习和小节记录 | 读写 | 恒力 | 三个原文件逐字节保持不变，代码未自动运行 |

在 1184×808 的 Windows 独立桌面上用未添加演练脚本的程序交错启动两份存档，四次均正常退出。一次立即重启同一存档时，WebView2 报资源忙（0x800700AA）。改为交错启动，给上次的编辑器留出退出时间后通过。只有隔离测试进程关闭了浏览器后台节流，正常启动参数保持不变。

存储与本地 HTTP 共 164 项检查通过，含 8 项首次入门检查，覆盖关闭进度恢复、标记异常和独立存档。可在工程目录运行 `python -B Tools/check_speed_intro_windows.py --build-dir Builds/Windows-0.11.4` 复测启动流程。

浏览器使用真实 Monaco 编辑器和 Pyodide，模拟 Unity 消息通道。共 219 项检查通过，其中 27 项专门检查首次入门、页面恢复、草稿保留和手动重看的行为。

在 800×600 的七关演练里，76 项检查全部通过。直接离开读写页去第三关、从第三关返回第四关、再去第五关并返回第四关，都能打开预期页面。演练使用隔离的 Windows 测试副本，通过 Unity UI Toolkit 触发控件，未操作系统鼠标。

本机未找到 Unity Editor。此预览沿用 0.11.1 Windows Mono Player 的引擎和场景，重新编译 32 个运行时脚本并核对 25 个离线编辑器文件，未构建安装包。

## 0.11.3　第四关直接接收 Python 返回的推力

[本版检查数据](Documentation/verification-summary-v0.11.3.json) · [恒力练习速度曲线](Documentation/speed-positive-1000.png) · [指令与电机推力](Documentation/force-positive-1000.png) · [负向推力](Documentation/force-negative-1000.png)

第四关取消了电机指令和默认 PID 程序的 ±6 N 限幅。手动滑块、位置控制和两关倒立摆的推力范围不变。仍保留 40 ms 指令延迟和 120 ms 电机时间常数。旧版完全未改的默认 PID 程序会加载新版示例，其他代码原样保留。

| 检查对象 | 实测结果 |
| --- | --- |
| 恒力练习 | 800×600，目标 +0.82 m/s，运行 `return 1000` 共 100 步。第 3 拍电机推力约 +153.52 N，第 100 拍约 +1000 N，车速约 +961.75 m/s |
| 主编辑器 | 真实 WebView2 和 Pyodide 共运行 316 步。正负 1000 N 的指令都原样入队，手写比例控制和修改增益后的默认 PID 输出均超过 6 N。第五关的同一大指令保持在 6 N 范围内 |
| 物理模型 | 速度、手动输入和位置模型共 55 项检查通过。24 组控制器交叉验证共 34,900 步，另测 49 组增益共 73,500 步。速度模型与独立 RK4 参考的最大差约 3.06 × 10⁻¹³ |
| 日常启动入口 | 启动脚本指向 0.11.3。用独立存档启动未经演练脚本修改的程序，确认从旧默认程序加载新示例，回到「恒力」练习，仿真时间为 0 |
| 存档与数值范围 | 用独立文件检查旧示例、修改过的代码、独立练习和备份。测试恒力 ±6.001、±1000、10⁸ 和 10⁵⁰ N。对超出双精度范围的积分结果，模型拒绝写入无效状态，重置后可以再运行 |
| 网页编辑器 | 真实 Monaco、Pyodide 与模拟 Unity 通信接口共 192 项检查通过，含 33 项推力专项检查 |

本机未找到 Unity Editor。本地预览沿用 0.11.1 Windows Mono Player 的引擎和场景，已重新编译 32 个 C# 运行时脚本并核对 25 个离线编辑器资源，未制作安装包。Windows 专项演练使用独立桌面与测试副本，通过程序内部消息运行，未操作用户鼠标或个人存档。首次演练中 WebView2 意外退出（0x80004005），换用较短测试路径后通过，具体原因未确认。

隐藏桌面上的全课程演练有两次从第四关介绍页切到第五关时，编辑器未在 3 秒内确认保存。此后仅在演练进程禁用 WebView2 的后台计时器节流和窗口遮挡降速，800×600 下七关共 72 项检查全部通过，覆盖双向切课、±30 N 推力、停车和两种稳杆实验。正常启动参数未改动。没有在用户桌面上确认超时原因。

## 0.11.2　从手动施力到写出第一段控制代码

[验证数据与检查项目](Documentation/verification-summary-v0.11.2.json) · [回中实录](Documentation/spring-slider.mp4) · [读写](Documentation/speed-practice-intro.png) · [恒力](Documentation/speed-practice-constant.png) · [比例控制](Documentation/speed-practice-p.png)

本机未找到 Unity Editor，使用 0.11.1 的 Windows Mono Player 和原有场景资源，重新编译 32 个 C# 运行时脚本。已核对本地预览程序集和 25 个离线编辑器文件的哈希。本轮没有重新导入 Unity 工程，也没有构建安装包。

| 检查对象 | 实测结果 |
| --- | --- |
| 日常启动入口 | 启动脚本选中 0.11.2。用独立存档启动该程序，1184×808 下第四关进入「读写」，编辑器就绪，仿真时间为 0，未自动执行代码 |
| 七关演练 | 800×600 下 70 项通过。推力滑块从右侧和左侧回中分别用时 0.32049 和 0.32034 秒，松手立即撤掉指令。覆盖回中途中再抓、拖出轨道、Esc 和重置 |
| 关卡衔接 | 800×600 下 34 项通过。第三关看演示或一直按住滑块均不会自动得分。手动推动车后松手滑行可以点亮关卡 |
| 第四关实操 | Windows WebView2 中 24 项通过，共运行 410 步。目标从 +1 改为 −1 m/s，恒力程序的 140 步始终请求 +0.8 N。比例程序运行 270 步，变更目标前后的末次速度分别为 +0.8333 和 −0.8332 m/s。三次从第四关切到第五关再返回，练习与主草稿互相独立 |
| 编辑器 | 无头 Chrome 使用模拟的 Unity 通信接口及真实 Monaco、Pyodide。159 项通过，其中入门练习 51 项。小窗口的 PI、PID 长程序需要在编辑区内滚动，运行按钮保持可见 |

课程和衔接演练在独立桌面运行测试副本，向 Unity UI Toolkit 发送指针事件。第四关实操使用测试副本中的 WebView2。未操作用户鼠标或个人存档。早期切换练习时出现的保存超时已修复。一次全课程演练中 WebView2 意外退出（0x80004005），改用较短测试路径后同一运行时通过，具体原因尚未确认。

已有本机 0.11.1 基础程序、.NET SDK 和最新离线编辑器资源时，可在工程目录运行 `python -B Tools/build_runtime_preview.py` 生成独立预览。将环境变量 `CONTROLLAB_RUNTIME_CHECK` 设为输出中 `Check` 后的绝对路径，将 `Player` 后的路径传给 `python -B Tools/run_force_rehearsal.py --width 800 --height 600 --build-dir` 即可重跑七关演练。

## 0.10.0　对比控制器，分清速度与位置

[增益实验与实测曲线](Documentation/GAIN_ANALYSIS.md) · [本版验证摘要](Documentation/verification-summary.json)

| 检查对象 | 实际验证范围 |
| --- | --- |
| Windows 构建 | Unity 6000.5.7f1，32 个运行时脚本和 3 个编辑器脚本通过源码检查。未加演练脚本的程序在 1366×768 下恢复独立测试存档，停留在第五关，草稿仍在，未自动执行 |
| Python 与 C# | 49 组共 73,500 步。用 CPython 运行随包示例，直接调用项目 C# 模型。覆盖第四、五关的 7 个对比预设。逐步输出和 0.9.0 完全一致 |
| 编辑器 | Playwright 无头 Chrome、模拟 Unity 消息和实际 Pyodide 共 108 项通过，包含 322×399 编辑区、修改提示、撤销、试跑和切课。构建内 24 个资源与清单吻合 |
| Windows 演练版 | 独立桌面和存档，使用 WebView2 与实际 Pyodide。通过 Unity 的消息处理入口触发六组试跑，2,136 步。切回三章草稿另跑 24 步。试跑不改草稿、不发标记，停止后切图保留样本。纯 P 为 30 的试跑与手动配置每步相同 |
| 界面与过关 | 修正 800×600 下三个图表按钮边框相叠的问题。再次检查间距、近两秒读数与讲解弹窗。课程演练 41 项通过，覆盖手动推力、代码接管、停车、十秒平衡、自由返回与标记保存 |

编辑器交互和 Unity 曲线分别验证。演练脚本调用与界面相同的消息入口及按钮事件，未用系统鼠标逐个点击。Unity 的屏幕截图只包含 Unity 图层，右侧原生编辑器由独立浏览器截图检查。本次没有制作安装包或发布 GitHub Release。

复跑时，在本地构建和源码检查完成后，从工程目录按顺序执行。涉及 WebView2 的演练依次运行。

~~~powershell
python -B Tools/GainAnalysis/analyze.py --expect-version 0.10.0
python -B Tools/run_gain_rehearsal.py --build-dir Builds/Windows --width 1366 --height 768
python -B Tools/run_gain_rehearsal.py --build-dir Builds/Windows --width 800 --height 600 --trials
python -B Tools/run_force_rehearsal.py --build-dir Builds/Windows --width 800 --height 600
~~~

## 0.9.0　从第一次拖车到认识运动

本次将首次体验和复习分开处理。实际拖动车约 4 厘米后松手即可通过，即使杆倒下也会获得第一枚标记。按住鼠标时保持当前场景。首次通过后会显示约 3.2 秒的过关动画，最后一段小车和杆平滑回到初态。窗口失焦、打开设置或选课时不会消耗这段倒计时。学员可点「继续练习」留在第一关。复习时只在学员主动选择后换课。

[查看过关动画](Documentation/first-to-second.mp4) · [查看第二关初态](Documentation/journey-second.png) · [查看通关记录](Documentation/course-menu-v09.png) · [查看本次测试汇总](Documentation/verification-summary-v0.9.0.json)

| 范围 | 结果 |
| --- | --- |
| 类型检查及构建 | Unity 6000.5.7f1，32 个运行时脚本和 3 个编辑器脚本通过，Windows x64 版本 0.9.0 构建成功 |
| 首次过关与回访 | 800×600、1366×768 各 30 项通过，检查空点不计分、首次拖倒、自动进入第二关、初始读数、关卡菜单、重复练习、主动前进、演示不自动计分、手动撤力计分和顶部按钮布局 |
| 继续练习 | 800×600 另外 12 项通过。设置页停留超过完整倒计时后回到原处，点击继续练习后，第一关保持开放且标记保留 |
| 存档 | 12 项独立检查通过。六个标记保存在独立的 `lesson-badges.json` 和备份中，原 v5 课程进度格式不变。另启动未加入演练脚本的 0.9.0 程序，读回独立测试存档，确认停在第一关、标记保留、「下一关」可用 |
| 推力和代码关卡 | 800×600、1366×768 各 35 项通过。使用指南里的 Python 函数和内置示例运行速度、停车和平衡实验。验证顶部按钮切换成功、新课程不自动运行、标记回读与第六关回顾入口 |

演练版按类型检查的源文件清单单独编译，并加入测试协程。在独立 Windows 桌面中调用与鼠标相同的拖车入口，通过 Unity UI Toolkit 发送按钮、滑块及按键事件。视频取自隔离演练时渲染的 199 帧，按过场计时编码。没有使用学员存档或控制实体鼠标。首轮并行测试有一次第四关 WebView2 进程退出，错误码为 `0x80004005`。后续单独复跑成功，未确认该次退出原因。

### 复跑关卡检查

在本工程下执行。下列构建命令生成独立目录，避免旧窗口正在使用同名文件。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Source.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Windows.ps1 -SideBySide
python Tools/run_journey_rehearsal.py --build-dir Builds/Windows-0.9.0 --width 800 --height 600
python Tools/run_journey_rehearsal.py --build-dir Builds/Windows-0.9.0 --width 1366 --height 768
python Tools/run_journey_rehearsal.py --build-dir Builds/Windows-0.9.0 --width 800 --height 600 --stay
python Tools/run_force_rehearsal.py --build-dir Builds/Windows-0.9.0 --width 800 --height 600
python Tools/run_force_rehearsal.py --build-dir Builds/Windows-0.9.0 --width 1366 --height 768
```

## 历史 0.8.0　推力与速度

第三章通过滑块给电机 −6 至 +6 N 的指令。控制周期为 20 ms，指令延迟 40 ms，电机时间常数 120 ms。小车质量为 1 kg，线性阻力系数为 0.8 N·s/m。第三、四章共用同一动力学模型。手动模式撤力后，电机仍会短暂出力，阻力随后使车逐渐减速。

在第三章，画面先随车移动，再由轨道滚动表示持续位移。车轮角度与轨道相位取自同一段路程。动画在相邻两次物理采样间插值，读数直接来自物理状态。两支箭头分别表示实际电机推力和车速，长度为非线性显示，精确数值以读数为准。

「看演示」从静止出发，先施加 +1.6 N，3 秒时改为 −0.8 N，6 秒时撤力。第 10 秒结束演示，速度仍按模型演化。演示与手动实验均可中途接管。讲解、菜单、设置和换肤会暂停实验。

### 本轮结果

该版本的[验收汇总](Documentation/verification-summary-v0.8.0.json)分开记录教学模型、可分发程序和自动演练。六章均可自由切换。[课程菜单](Documentation/course-menu-v08.png)来自 800×600 演练，[反推](Documentation/force-braking.png)和[滑行](Documentation/force-coasting.png)直接取自正式构建输出的[视频](Documentation/force-in-motion.mp4)。

| 范围 | 结果 |
| --- | --- |
| 编译和构建 | 30 个运行时脚本及 3 个编辑器脚本通过类型检查。Unity 6000.5.7f1 完成 Windows x64 构建 |
| 推力与速度 | 16 项模型检查通过。第三、四章在相同的 600 步输入下逐步对照。独立 0.5 ms 步长 RK4 复算的最大绝对差约 5.94 × 10⁻¹² |
| 控制与存档 | 速度 PID 28 项、位置控制 26 项、倒立摆 16 项、偏好与进度 197 项、草稿及本地服务 156 项均通过。另核对 6500 步位置控制、3000 次平衡指令和起始倾角 +5°、±10° 三组共 1500 步 |
| 演示录像 | 可分发的 Windows 程序按 30 帧/秒输出 1152×720 原始画面。包含前后停留共 11 秒，330 帧全部解码，通过起步、反推、换向和滑行等 6 项检查 |
| 独立测试版 | 800×600 和 1366×768 各完成 31 项检查，退出码均为 0。覆盖六张卡片、滑块指针事件、方向键、讲解暂停与恢复、车轮及轨道运动、自由换课和内嵌 Python 执行 |
| 分发文件 | 便携包 204 个文件的 CRC 和内容全部与 Windows 构建对应。24 份离线课程资源及 23 份 Unity 元数据分别核对。安装包大小、SHA-256、更新清单相符，未启动安装器、在线升级或发布到 GitHub |

独立测试版从这次通过检查的 30 个运行时源文件编译，另外加入 [ForceRehearsal.cs](Tools/ForceRehearsal.cs)。它使用独立资料和独立桌面，沿 Unity UI Toolkit 发送按钮、指针与按键事件。第三章进入演示后，指针依次拖到 +2.5、−3、0、+2.5 N，松开后移出控件，四次读数均保持。重置后按八次右键得到 +0.8 N。

脚本把[指南](Documentation/COURSE_GUIDE.md)前两段 Python 交给内嵌运行时，再运行三个内置示例。恒力 +0.8 N 与手动实验都接近 +1 m/s。目标改为 −1 m/s 后，恒力控制仍向右，比例控制接近 −0.833 m/s，完整 PID 进一步消除误差。第五章停在 +1 m 附近，第六章维持平衡至 10 秒并回到中央附近。Unity 截图只含引擎绘制层，WebView2 的原生编辑区通过运行状态和实际控制结果核对。

**尚未完整复测的范围**　可分发程序在 800×600 窗口中完成了从新建小车进入课程、演示全程和手动结束演示的实测。一次 Windows 自动拖动本想停在 +2.5 N，松手后读到 −6 N。测试脚本现等待目标值与松手后两帧读数稳定，再移走指针。复跑时其他应用获得前台，脚本停止输入。两种尺寸的独立演练未复现该偏差。实际 Windows 键鼠全流程、Monaco 粘贴和 125% 缩放仍需在空闲桌面复核。

### 复跑方法

从 Unity 工程目录执行下列命令。实际窗口检查会使用鼠标和键盘，请在桌面空闲时串行运行。各测试均使用单独的资料目录。

```powershell
dotnet run --project Tools/VelocityCheck/VelocityCheck.csproj --configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Source.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Windows.ps1
python Tools/run_force_rehearsal.py --width 800 --height 600
python Tools/run_force_rehearsal.py --width 1366 --height 768
python Tools/check_force_windows.py --width 800 --height 600
python Tools/check_force_windows.py --width 1366 --height 768
python Tools/check_force_progression.py --width 800 --height 600
python Tools/record_force_demo.py
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Installer.ps1 -SkipPlayerBuild
python Tools/verify_force_package.py
```

独立演练工具需要本次的类型检查结果和 Windows 构建。它把测试副本与日志保存在 `Logs/Verification`。录制工具从单独的第三章资料启动可分发程序，调用「看演示」的同一套逻辑，使用 FFmpeg 或 Python 的 imageio-ffmpeg 编码。录制过程不采集桌面。打包前退出用于测试的 Player，避免正在读取的文件被占用。

## 历史 0.7.0　位置控制与倒立摆反馈控制

以下内容记录 2026-11-30 的历史验证，对应[当时的验收汇总](Documentation/verification-summary-v0.7.0.json)。历史测试不计入新版结果。

<!-- delivery-status:start -->
**本地 0.7.0 已完成所列范围的验收：**276 项 Windows 实际交互、69 项离线浏览器、197 项学习记录、156 项草稿／HTTP、26 项位置模型和 16 项平衡模型检查通过；真实 Python 的逐步交叉验证另行记录。安装器、便携 ZIP、清单与 24 个离线资源一致。本轮未执行实际安装或在线升级，也未发布 GitHub Release。 **当前没有合适的 125% 显示器，本轮未复验真实 125% 显示缩放；此项不计通过。**
<!-- delivery-status:end -->

第 5 章使用外层位置 P 产生速度目标、内层速度 PID 输出推力；位置目标 ±1.5 m，轨道边界 ±2.4 m。第 6 章使用位置反馈与角度 PD，**I=0**；界面默认起始倾角 5°、可选 ±10°，小车目标固定为 0 m，杆目标竖直 0°。两章实际执行独立 Python 草稿，含 40 ms 指令延迟、120 ms 电机响应和 ±6 N 限幅。

课程导航改为六章菜单；按需“讲解”不设任务门槛。存档 v5 可读 v1～v4，代码草稿按章隔离。所有外部浏览器消息按课程、修订、运行及步号核对，避免快速切课的旧结果作用到新实验。模型参数仅用于教学，未经 TITA 标定。

### 本轮独立检查

| 范围 | 结果 | 实际证据 |
| --- | --- | --- |
| 源码类型检查 | 30 个运行时文件、3 个 Editor 文件通过 | [报告](Logs/Verification/source-check/result.json)，不等于界面已运行 |
| 学习记录与偏好 | 197 项通过 | [报告](Logs/Verification/curriculum-progress-check/result.json)，含 v5 六章与旧记录迁移 |
| 按章代码草稿与本地 HTTP | 156 项通过 | [报告](Logs/Verification/curriculum-storage-check/result.json)，隔离资料目录，不触碰学员文件 |
| 位置控制 | 26 项、6,500 个真实 Python→C# 控制步通过 | [报告](Logs/Verification/position-check/result.json)与绑定的 trajectories.csv，独立 RK4 最大差约 2.85×10⁻¹⁴ |
| 平衡动力学 | 16 项通过 | [报告](Logs/Verification/balance-check/result.json)，独立质量矩阵细步积分最大状态差约 3.62×10⁻⁷ |
| 平衡示例交叉核对 | 六条轨迹、3,000 个 Python 输出通过 | [报告](Logs/Verification/balance-check/python-crosscheck.json)，最大力差约 1.78×10⁻¹⁵ N |
| 实际界面起始角数值补充 | 5°、−10°、+10°，共 1,500 步通过 | [报告](Logs/Verification/balance-ui-angles/result.json)，三局均完整 10 秒，单独统计、不并入上面的 16 项与 3,000 步 |
| 离线 Monaco/Pyodide | 69 项通过，控制台无 errors/warnings | [报告](Web/PidLesson/output/playwright/curriculum/result.json)，42 项原基线重跑＋27 项课程上下文检查，阻断非本机请求 |

5° 默认控制的峰值倾角约 5.522°、最大位移约 0.268 m；±10°会先摆至约 16.563°、最大位移约 0.753 m，再稳定。三局最终位置误差不超过 0.000945 m，角度绝对值不超过 0.000644 rad。这说明默认示例在所列初态有效，不证明任意扰动都能恢复。该补充是独立数值闭环，不能替代 GUI 验收。

离线课程资源为 **24 个文件、16,789,730 字节**；不含 manifest 自身及 Unity `.meta`。浏览器报告绑定当前资源清单与代码 SHA-256。这是独立浏览器检查，不能替代 Unity 原生 WebView2 的实际键鼠操作。

### 本轮 Windows 界面与交付包

<!-- curriculum-acceptance:start -->
最终 Windows Player 通过 **276 项实际交互检查**，各会话退出码均为 0，没有强制终止，运行日志无异常。使用真实 OS 键鼠、隔离资料与只读遥测；不把独立浏览器或模型检查算作 GUI 操作。

| 本轮实际窗口范围 | 检查数 | 正常退出会话 | 报告 |
| --- | --- | --- | --- |
| 新课程，1366×768 | 85 | 2 | [报告](Logs/Verification/curriculum-player-1366x768-retry1/result.json) |
| 新课程，800×600 | 85 | 2 | [报告](Logs/Verification/curriculum-player-800x600/result.json) |
| 两章可见／隐藏编辑器立即退出 | 43 | 8 | [报告](Logs/Verification/curriculum-immediate-exit-1366x768/result.json) |
| 第四章电机与曲线回归 | 63 | 1 | [报告](Logs/Verification/curriculum-speed-regression-1366x768/result.json) |

立即退出覆盖第 5、6 章各自可见／隐藏编辑器，共四种场景、八个编辑与重启会话。最后一笔中文粘贴后 500 ms 内发出 OS Alt+F4，不等待最终草稿遥测或磁盘写入；键盘触发的退出必须在清理前完成，随后核对保存内容与重启后的独立草稿。

初次标准窗口检查因报告文件被读取占用而中断，原始记录保留在 [未通过尝试](Logs/Verification/curriculum-player-1366x768/result.json)。报告写入增加短重试后，完整重跑到 `curriculum-player-1366x768-retry1`；初次部分通过数量不计入上述结果。前期 smoke 也不计入最终数量。

最终程序集 SHA-256：`2c6595b5d976ecff599b6d118a6f016e0d1c8c78d99530650eb65a84212b8064`。[构建日志](Logs/build-20261130-160652.log)包含成功与正常退出。核验器再次匹配 30 个运行时与 3 个 Editor 源文件、当前构建和最终 GUI 报告。

0.7.0 安装器 **33,431,334 字节**，便携 ZIP **42,313,221 字节、204 个文件**。ZIP CRC、build-info、程序集、原生宿主、许可、更新清单及 SHA256SUMS 均一致；24 个离线资源在源产物、Player 与 ZIP 中逐文件匹配。GUI 结束后已重新打包，先前被占用而未完成的 ZIP 不作为交付依据。

[0.7.0 汇总](Documentation/verification-summary-v0.7.0.json)记录每份报告与文件哈希。[当时的课程菜单](Documentation/course-menu.png)、[第 5 章](Documentation/chapter-five.png)、[第 6 章](Documentation/chapter-six.png)及紧凑窗口图均来自该版实际运行的截图。

**本轮限制：真实 125% 显示缩放未完成复验。**当前环境没有合适的 120 DPI 显示器，测试在执行课程检查前退出，0 项检查；[本次环境报告](Logs/Verification/curriculum-player-800x600-125pct/result.json)保留原始失败状态，Player 正常关闭。没有修改用户显示设置，没有把旧 0.6.0 DPI 结果或截图计入本轮。独立浏览器的 322×399 CSS 布局检查仍然有效，但不能替代原生窗口在真实 125% 显示器上的验收。
<!-- curriculum-acceptance:end -->

本轮不执行实际安装器、不测试缺失 Runtime 的安装过程、不运行 GitHub 在线升级，也不发布 Release。包哈希通过不能替代安装或在线更新验收。未来的 CEM 研究报告不计为本轮课程结果；旧电机参考如用于第四章曲线比较，只复核源哈希并标为历史参考，不重复计作新数值检查。

### 修改后的持续回归方法

下面命令从 `unity-prototype` 执行；每次修改后按相关范围重跑，不表示软件或助手在后台持续监测。数值／存储工具需要 .NET 9 SDK 与 Python 3；Windows 截图脚本还使用 Pillow。这些是开发检查依赖，不是学生运行软件的要求。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Source.ps1
dotnet build .\Tools\PositionCheck\PositionCheck.csproj --configuration Release
python .\Tools\PositionCheck\check.py
dotnet run --project .\Tools\BalanceCheck\BalanceCheck.csproj --configuration Release
python .\Tools\BalanceCheck\crosscheck.py
dotnet build .\Tools\BalanceCheck\UiAngles\UiAngles.csproj --configuration Release
python .\Tools\BalanceCheck\UiAngles\check.py
dotnet run --project .\Tools\PreferencesCheck\PreferencesCheck.csproj --configuration Release -- .\Logs\Verification\curriculum-progress-check
dotnet run --project .\Tools\PidStorageCheck\PidStorageCheck.csproj --configuration Release -- .\Logs\Verification\curriculum-storage-check\result.json
```

网页、默认控制器或协议有改动时，先重新构建网页并运行对应浏览器检查（脚本入口见 [Web/PidLesson/README.md](Web/PidLesson/README.md)），再构建当前 Windows Player。第四章电机 GUI 回归还依赖完整物理参考；新检出仓库没有 `Logs` 轨迹时，先执行以下两条命令生成，模型或默认速度控制器改变后同样需要重新生成：

```powershell
dotnet run --project .\Tools\PidGainCheck\PidGainCheck.csproj --configuration Release -- .
python .\Tools\PidGainCheck\crosscheck.py --project-root .
```

实际窗口测试会占用鼠标、键盘和焦点，必须串行执行，使用新的隔离报告目录，不要覆盖失败记录：

```powershell
python .\Tools\check_curriculum_windows.py --width 1366 --height 768 --output Logs/Verification/curriculum-player-1366x768
python .\Tools\check_curriculum_windows.py --width 800 --height 600 --output Logs/Verification/curriculum-player-800x600
python .\Tools\check_curriculum_windows.py --width 800 --height 600 --dpi125 --output Logs/Verification/curriculum-player-800x600-125pct
python .\Tools\check_curriculum_exit_windows.py --width 1366 --height 768 --output Logs/Verification/curriculum-immediate-exit-1366x768
python .\Tools\check_pid_motor_windows.py --width 1366 --height 768 --output Logs/Verification/curriculum-speed-regression-1366x768
```

125% 测试要求已有对应缩放的显示器，不会为了凑结果修改系统缩放。立即退出测试在最后一次 OS 粘贴后 500 ms 内发出 Alt+F4，不等待草稿遥测或写盘；退出完成后核对文件，再重开确认。窗口操作完成并退出 Player 后打包，最后执行 `python Logs/verify_curriculum_delivery.py`。该校验器不启动 GUI、不安装、不上传；缺少当前完整证据即失败。若本轮明确记录没有合适的 125% 显示器，才可显式加 `--accept-unavailable-dpi`；校验器仍要求本次环境不可用报告和正常退出证据，将真实 125% 标为未测、不计入通过，其他范围和包仍必须通过。换用重试目录时传入它的 `--standard-report`、`--compact-report`、`--dpi-report`、`--exit-report` 或 `--speed-report`。

`Logs/verify_curriculum_delivery.py` 是**本工作区的交付证据整理工具**，依赖同目录的历史 `verify_chapter_four_delivery.py`、已完成的本地报告和历史电机轨迹。`Logs` 被 Git 忽略，因此仅克隆仓库不会自动获得这些依赖，不能把该命令当作开箱即用的常规测试。后续开发的持续回归入口是上面列出的 `Tools` 数值、存储和 Windows 检查脚本；交付整理脚本只在具备对应本地证据时执行。

## 历史：0.6.0 电机响应、控制延迟与曲线放大

Python 的 `control(target, actual, dt)` 返回期望推力，限幅仍为 ±6 N。命令经两个固定步、合计 **40 ms** 的队列延迟后进入电机；电机等效出力以 **0.12 s 时间常数**逐渐响应。模型对电机和小车的耦合连续方程做解析积分，固定步长 0.02 s。延迟由仿真步数决定，不受 Python 的实际运行耗时或渲染帧率改变。这些是教学参数，未经 TITA 或其他实车标定。

曲线可在 **最近 10 秒／最近 2 秒**之间切换。放大时纵轴根据窗口内的实际速度与目标速度自适应，并显示数值刻度；最小范围为 0.2 m/s。所有模式保留最近 10 秒的原始采样，不平滑曲线。停止后仍可放大；切换视图不推进仿真、不执行 Python。重置清除电机出力、延迟队列及曲线，保留当前放大模式；再次启动软件恢复默认 10 秒视图。存档仍为 schema v4，与 0.5.0 兼容。

已通过 **28 项模型数值检查**；独立细步 RK4 与解析模型的最大差为 `2.32×10⁻¹³`。另有 **24 组参数、36,000 步**实际 C# 模型与 Python 控制器交叉核对通过。`kp=30、ki=kd=0` 在新模型中出现持续振荡，25～30 秒的实际速度约为 `0.656～1.255 m/s`；默认 `kp=4、ki=2、kd=0.1` 峰值约 `1.011 m/s`，20 秒时约 `1.000 m/s`。完整模型说明见 [PID_MOTOR_MODEL.md](Documentation/PID_MOTOR_MODEL.md)，本轮原始数值证据见 [模型检查](Logs/Verification/pid-motor-check/result.json)、[增益扫描](Logs/Verification/pid-motor-gain-audit/source-model-result.json)和 [Python 交叉核对](Logs/Verification/pid-motor-gain-audit/crosscheck-result.json)。

网页侧重新执行 **42 项检查，全部通过**，覆盖 `322×399`、`360×480`、`540×780` CSS 视口、正常编辑、错误提示、长错误内部滚动和重新运行／停止。`322×399` 对应 800×600 物理窗口在 125% 显示缩放时的紧凑编辑区。所有非 loopback 请求均阻断，控制台 0 errors／0 warnings；这是独立 Chromium 检查，不等同于 Unity 内嵌界面验证。新版 [网页报告](Web/PidLesson/output/playwright/result.json)记录了源码哈希及资源清单哈希，离线资源为 **22 个文件、16,786,174 字节**。

本地 **0.6.0 安装器与便携 ZIP 已生成并核对**。安装器为 **33,417,230 字节**，SHA256 为 `bc255f2d1eaf94757a312067271a081b65d6e36e5b9f1b6a12c51d0349aeeb4b`；便携 ZIP 为 **42,302,475 字节、202 个文件**。清单、四项 SHA256SUMS、ZIP CRC、构建标记、程序集和原生插件均匹配；22 个离线资源在源码产物、Player 与 ZIP 中逐文件一致。此项是包内容核验，**没有运行安装器、缺失 Runtime 安装或在线升级**，也没有上传发布。

最终 Windows 构建通过 **308 项主交互检查**，全部使用真实操作系统鼠标、键盘及只读遥测，隔离学员资料。受检会话均正常退出、退出码 0，运行异常列表为空；没有强制终止。

| 本轮范围 | 数量 | 证据与重点 |
| --- | --- | --- |
| 电机与曲线，1366×768 | 63 | [报告](Logs/Verification/pid-motor-1366x768/result.json)：真实编辑 Python，默认 PID、纯 P 大增益、指令反向、运行／暂停缩放及原始样本保留 |
| 电机与曲线，800×600 | 63 | [报告](Logs/Verification/pid-motor-800x600/result.json)：相同计算与曲线行为，小窗口按钮和数值刻度完整 |
| 第四章完整回归，1366×768 | 65 | [报告](Logs/Verification/chapter-four-motor-1366x768/result.json)：编辑、执行、错误恢复、设置／换肤、章节导航、草稿及重启 |
| 第四章完整回归，800×600 | 65 | [报告](Logs/Verification/chapter-four-motor-800x600/result.json)：上述完整流程在紧凑窗口重跑 |
| 真实 125% DPI，物理 800×600 | 28 | [报告](Logs/Verification/pid-motor-dpi-800x600/result.json)：真实 120 DPI 显示器，Unity 客户区与渲染均为 800×600；WebView 为 322×399 CSS 像素、DPR 1.25 |
| 编辑后立即退出，1366×768 | 24 | [报告](Logs/Verification/pid-immediate-exit-motor-1366x768/result.json)：OS Ctrl+V 后立即 OS Alt+F4，编辑器可见／隐藏两种场景，退出后核对草稿并重启 |

立即退出验收不等待最后一笔 `pidCode` 遥测，也不等待磁盘 debounce。主报告中，从 OS 粘贴返回到请求 Alt+F4，编辑器可见时约 0.0012 ms，切到第三章隐藏编辑器后约 121 ms；这些是测试工具的调用间隔，不是保证的系统响应时间。另在独立资料目录完整重复 **24 项检查通过**，四个会话正常退出，见 [重复报告](Logs/Verification/pid-immediate-exit-motor-1366x768-repeat/result.json)，不加到上述 308 项。早期工具直接投递 `WM_CLOSE` 时留下的失败记录保留为 [输入／关闭次序诊断](Logs/Verification/pid-immediate-exit-motor-1366x768/result-posted-close-race.json)；最终工具使用与粘贴相同的真实 OS 键盘输入路径关闭，没有修改产品的草稿或退出保存逻辑。

界面回归中出现的窗口失焦和初始 DPI 放置中断保留在对应目录的 `result-focus-interrupted.json`、`result-startup-dpi-interrupted.json`，不计作通过。最终报告均完整重跑通过。高 DPI 的运行与错误截图经过人工检查：编辑器、错误反馈、运行／重新运行、停止及恢复示例均在窗口内。错误截图捕获了 Worker 重新准备的瞬间，之后的恢复示例、运行和停止已由真实点击验证；没有缩放或重采样截图来代替真实高 DPI 运行。

学习记录 **147 项**、Python 草稿／HTTP **97 项**、native 宿主 **30 项**沿用 0.5.0 报告；本轮逐项复核对应报告与源码哈希全部一致，不声称这 274 项重新执行。0.5.0 的完整记录保留于 [verification-summary-v0.5.0.json](Documentation/verification-summary-v0.5.0.json)。

**27 个运行时文件、3 个 Editor 文件**通过源码检查，零错误、零告警。最终 [构建日志](Logs/build-20261123-152514.log) 包含 `CONTROLLAB_BUILD_OK` 和正常退出；程序集 SHA256 为 `b8b448e250fb07dfd8c43e82f078fb337ae2e5487b60375425d1b72789f975cb`。交付核验同时要求所有 GUI 报告晚于该构建，当时源码、模型、浏览器资源、Player 和安装包相互对应。历史完整汇总见 [verification-summary-v0.6.0.json](Documentation/verification-summary-v0.6.0.json)，包核验见 [motor-installer-package.json](Logs/Verification/motor-installer-package.json)。

以下为本轮原始 Windows 截图，旧版截图仍以原文件名保留：

![0.6.0 第四章标准窗口](Documentation/chapter-four-motor.png)

![纯 P 增益 30 的最近 2 秒曲线](Documentation/chapter-four-motor-zoom.png)

[800×600 紧凑窗口](Documentation/chapter-four-motor-compact.png) · [紧凑窗口放大](Documentation/chapter-four-motor-zoom-compact.png) · [真实 125% DPI](Documentation/chapter-four-motor-dpi-ready.png) · [高 DPI 错误反馈](Documentation/chapter-four-motor-dpi-error.png)

本轮验证以 Windows Player 为边界。未验证实体机器人、其他平台、Editor 内嵌、实际安装或 GitHub 在线更新；电机与延迟参数仍为教学假设。独立数值、浏览器、GUI、历史证据复用与包内容核验在汇总中分别列出。

## 历史：0.5.0 增益响应补充核验

针对 `kp=30、ki=kd=0` 没有振荡的反馈，新增 **24 工况、36,000 步**实际 C# 模型输出，并执行实际 Python 控制器与独立恒力解析模型逐步交叉核对，位置、速度、推力和命令最大绝对差均为 0。随后在当前 Windows 0.5.0 内通过真实键鼠修改 Python，完成 **9 场景、41 项检查**，全部通过；8 组固定参数中观察到的相同步号状态与密采参考最大差约 2.22×10⁻¹⁵。另一个场景为运行中真实滑块正负反向。

`kp=30` 收敛至 0.974026 符合当前理想一阶对象；`kp=120/200/1000` 有持续快速波动，较高积分有超调，较高未滤波微分也会导致抖动。当前曲线没有删样或平滑，但 10 秒横轴与像素尺度使快速波动不明显。本轮没有修改生产模型、默认代码、程序版本或安装包；原有用户窗口及草稿保留。GUI 测试使用隔离资料，正常退出且运行异常为空。此补充不重复计入下方发布前 302/335 项结果。

完整说明与放大曲线见 [PID 响应核验](Documentation/PID_RESPONSE_AUDIT.md)，数值、Python 交叉和实际软件证据分别为 [24 工况](Documentation/pid-model-audit.json)、[交叉核对](Documentation/pid-controller-crosscheck.json)、[41 项 GUI 摘要](Documentation/pid-gui-audit.json)。工具见 [PidGainCheck](Tools/PidGainCheck/README.md)。

## 历史：0.5.0 第四章 Python PID 验收

第四章可直接从顶部进入，无先修或过关门槛。左侧保留目标滑块、实际速度、小车与最近 10 秒曲线，右侧为 Python 编辑器和运行操作。两种窗口尺寸下页面无需滚动，代码区可独立滚动。Monaco **0.57.0**、Pyodide **314.0.8** 与 Python 标准库随软件打包，由本机 HTTP 服务加载；Python 在独立 Worker 中执行。

控制函数为 `control(target, actual, dt)`，返回推力 N；Unity 用 `0.02 s` 固定步长计算 `m·dv/dt = F − b·v`。小车质量 1 kg、阻力系数 0.8 N·s/m、推力上限 ±6 N。目标速度只是控制器的输入，不直接设置实际速度。循环轨道保留累计位移，以轮子和刻线运动表现行驶，避免轨道端点打断调参。默认 `kp=4、ki=2、kd=0.1`，包含测量微分与条件积分。

本轮 **302 项 Windows 实际交互检查全部通过**：第四章 1366×768、800×600 各 65 项；编辑后立即退出 24 项；第三章 800×600 回归 47 项；第二章 800×600 回归 74 项；第一章 1366×768 回归 27 项。测试使用操作系统鼠标、键盘、真实 Monaco 文本粘贴与只读遥测，资料目录独立。受检查会话均正常退出，退出码 0，运行异常列表为空。

| 检查范围 | 实际覆盖 |
| --- | --- |
| 真实 Python 控制 | 默认 PID 在正、负目标下收敛；实际修改为纯 P 后，目标 1 m/s 时稳态约 0.8333 m/s；返回零推力时小车不被目标直接驱动 |
| 速度与曲线 | 目标、实际速度分别显示，与模型同帧值一致；滑块正负值、键盘 Home/End 和方向键可用；停止时保留读数与曲线，重置清空实验 |
| 代码编辑 | 在内嵌 Monaco 中通过真实输入修改、粘贴中文、重新运行、恢复示例；代码区与 Unity 滑块、设置之间可切换焦点 |
| 错误与恢复 | 语法错误、NaN、运行异常、控制函数死循环均停止并显示原因；顶层死循环可点击停止；修改代码后可重新运行，不损坏物理状态 |
| 暂停与导航 | 设置及换肤期间隐藏原生编辑器并暂停，回来保留本轮 Python 状态和实验；切换章节后重新进入第四章，运动归零，草稿保留 |
| 存档与退出 | 草稿独立保存；重启恢复章节与中文代码，实际速度为 0、目标为默认 1 m/s，不自动执行；编辑器可见或切到第三章后立即退出，最后一笔均保存 |
| 小窗口 | 1366×768 与 800×600 下导航、目标滑块、场景、曲线、运行/停止及错误反馈可见且不重叠；没有页面级滚动 |

立即退出检查故意不等待草稿遥测或 500 ms 磁盘延迟：可见编辑器在 OS 粘贴返回约 0.003 ms 后请求关闭，隐藏编辑器场景约 121 ms 后关闭。两者均正常退出并重启，核对保存的完整源代码。退出前会向编辑器请求最新快照，保存失败时保持窗口打开并显示原因。另有一次独立真实 Player 焦点检查通过，作为问题定位证据，不重复计入上述 302 项。

独立检查另有 **335 项通过**，与 Windows 界面检查分别统计：

| 范围 | 数量 | 证据 |
| --- | --- | --- |
| 本地 Monaco/Pyodide，headless Chromium | 38 | [0.5.0 网页报告归档](Logs/Verification/pid-motor-baseline/web-before-dpi/Web/PidLesson/output/playwright/result.json)；阻断非 loopback 网络，控制台 0 errors/0 warnings |
| 实际 PID 模型源码 | 23 | [PID 数值报告](Logs/Verification/pid-check/result.json)；恒力解析基准、独立 RK4、P/PI/PID、饱和及非法输入 |
| 学习记录与独立偏好 | 147 | [存储报告](Logs/Verification/chapter-four-progress-check/result.json)；schema v4、v1/v2/v3 迁移、备份、错误与原件保护 |
| Python 草稿及本地 HTTP | 97 | [草稿与 HTTP 报告](Logs/Verification/pid-storage-check/result.json)；UTF-8/64 KiB、备份恢复、原子写、文件锁、资源与路径边界、并发及释放 |
| 原生 WebView2 宿主 | 30 | [原生桥报告](Tools/WebViewHost/build/smoke-result.json)；使用隐藏 Win32 窗口，与真实 Player 操作检查分开 |

开发中修复了三个实际界面问题：局部相机视口留下旧 UI 残影；默认 Label 边距导致紧凑布局重叠；Monaco 取得焦点后 Unity 滑块键盘失效。分别增加全窗口背景清除、整理边距与轴标签高度、在编辑器外点击时归还 Player 焦点；最终构建完整重跑以上界面检查通过。草稿还补充退出握手、损坏主稿恢复与保存失败处理，避免仅依赖定时保存。

**27 个运行时文件、3 个 Editor 文件**通过源码检查，零错误、零告警。最终构建日志 [build-20261123-133803.log](Logs/build-20261123-133803.log) 包含 `CONTROLLAB_BUILD_OK`、成功构建及正常退出记录。程序集 SHA256：`dbb8874f1ef7d5bf0d1fed9d53ae809cbf0d9b83f420bd23d4a2356632488f30`。原生插件 SHA256：`4110441640207f7b61b3a4551a0ed111ab101f07c1b7a3344d35d9ec81d55984`。

界面复跑时，在 Unity 工程目录串行执行，避免争用鼠标：

```powershell
python Tools/check_chapter_four_windows.py --width 1366 --height 768
python Tools/check_chapter_four_windows.py --width 800 --height 600
python Tools/check_pid_immediate_exit_windows.py --width 1366 --height 768
python Tools/check_chapter_three_windows.py --width 800 --height 600
python Tools/check_chapter_two_windows.py --width 800 --height 600
python Tools/check_player_windows.py --width 1366 --height 768
```

独立检查的构建与运行方法见 [网页](Web/PidLesson/README.md)、[PID 模型](Tools/PidCheck/README.md)、[存储](Tools/PreferencesCheck/README.md)、[草稿与 HTTP](Tools/PidStorageCheck/README.md) 和 [原生宿主](Tools/WebViewHost/README.md)。完整 Windows 报告位于 `Logs/Verification/chapter-four-1366x768`、`chapter-four-800x600` 和 `pid-immediate-exit-1366x768`。

本地 **0.5.0 安装器与完整便携 ZIP 已生成并核对**。安装器为 33,422,957 字节，SHA256 为 `070d21c77081ec0b0f973a708e946809ff2867359386d03dddbaf136568c88b7`；便携 ZIP 为 42,300,350 字节、202 个文件。更新清单大小与哈希、四项 `SHA256SUMS`、ZIP CRC、构建标记、程序集、原生插件、第三方声明均一致。全部 22 个离线课程资源共 16,785,829 字节，源码产物、Player 与 ZIP 三者逐文件一致。该批次汇总见 [verification-summary-v0.5.0.json](Documentation/verification-summary-v0.5.0.json)，包报告见 [chapter-four-installer-package.json](Logs/Verification/chapter-four-installer-package.json)，旧批次归档为 [verification-summary-v0.4.0.json](Documentation/verification-summary-v0.4.0.json)。旧 0.4.0 包与历史安装/在线升级结果不作为本轮安装证明。

以下为实际 Windows Player 截图，包含原生 WebView2 编辑器：

![第四章标准窗口](Documentation/chapter-four.png)

![第四章紧凑窗口](Documentation/chapter-four-compact.png)

当前边界：内嵌代码编辑仅支持 **Windows 独立 Player**，Unity Editor 中第四章提示构建预览；本轮没有验证其他平台或 Editor 内嵌。草稿、课程与 Python 资源可离线使用；若电脑缺少 WebView2 Runtime，安装器调用微软 Bootstrapper 联网补齐，所以首次安装不能保证全离线。本机已有 Runtime，未执行缺失 Runtime 的真实安装、实际安装器或在线升级；安装依赖分支仅完成静态编译、签名和校验检查。未测试实体机器人、倒立摆 PID 或强化学习。

## 历史：2026-11-23 第三章速度控制验收

第三章直接从顶部进入，暂时收起杆。滑块设定 `−1.5～+1.5 m/s`，松手后保持指令；车旁显示实际速度。独立速度模型以 `0.02 s` 固定步长、最高 `3 m/s²` 加减速。“停止”清除指令并减速，“重置”回到中央。到达 `±2.3 m` 端点时指令与速度归零，可直接反向驶离。

本轮 **195 项 Windows 实际交互检查通过**：第三章 800×600、1366×768 各 47 项，第二章 800×600 回归 74 项，第一章 1366×768 回归 27 项。全部使用真实操作系统鼠标或键盘及只读遥测，隔离测试资料；最终会话正常关闭，退出码为 0，运行异常列表为空。

| 检查范围 | 实际覆盖 |
| --- | --- |
| 滑块与读数 | 正负速度、松手保持、中心归零、目标与实际速度分别显示且与同帧模型一致；键盘左右键每次恰好 `0.05 m/s`，Home/End 到两端 |
| 停止与边界 | 停止保留减速过程，重置清除状态；两端位置受限，指令和速度归零，可反向离开；拖车不能绕过滑块 |
| 自由导航 | 进入第三章无先修门槛；点击当前章不重置；第三章与前两章切换时各自从静止开始，第一、二章仍共享原倒立摆实验 |
| 设置与换肤 | 打开设置及外观编辑精确暂停位置、速度、目标与物理时间；保存外观后沿原轨迹继续，不重复入场动画 |
| 继续学习 | 正常退出保存第三章；重启恢复章节与外观，运动状态和指令从零开始；关闭、重新开启继续学习开关不丢课程记录 |
| 小窗口 | 两种尺寸的标题、场景标注、滑块、导航和底部操作均在窗内，互不遮挡，不需要滚动 |

首次 800×600 运行的测试工具在鼠标松开后只等了 35 ms，短于遥测的 50 ms 发布间隔，因此把倒数第二个拖动位置误当成最终目标。检查工具现等待松手后的两个新遥测帧，再执行原有严格保持断言；未修改产品输入逻辑或放宽断言。两种尺寸均完整重跑通过，首次失败报告保留为 `Logs/Verification/chapter-three-800x600/result-before-pointer-sync.json`。

存储源码检查 **104 项通过**，覆盖 schema v3、旧 v1/v2 迁移、独立偏好、备份与错误处理。新速度模型检查 **18 项通过**，覆盖确定性步进、加速度限制、正反向、平滑制动、两端限位、非法输入和重置。它们分别使用实际 C# 源码执行，不计入上述界面检查。

21 个运行时文件、3 个 Editor 文件通过源码检查；构建日志 [build-20261123-005159.log](Logs/build-20261123-005159.log) 包含 `CONTROLLAB_BUILD_OK`。程序集 SHA256 为 `5a13e47e0758dd02ea26047056547860e904feaa62d2b7cfa47b54f58b809478`。本轮未重复旧更新器的 46 项契约检查或倒立摆 19 组重放；其报告沿用，倒立摆源码和冻结参考数据的哈希另外核对。

复跑第三章时，在 Unity 工程目录依次执行，避免多个窗口检查同时争用鼠标：

```powershell
python Tools/check_chapter_three_windows.py --width 1366 --height 768
python Tools/check_chapter_three_windows.py --width 800 --height 600
dotnet run --project Tools/VelocityCheck/VelocityCheck.csproj -- Logs/Verification/velocity-check/result.json Assets/ControlLab/Scripts/VelocityCartModel.cs
```

本地 0.4.0 安装器与完整便携 ZIP 已生成；安装器大小及 SHA256 与更新清单一致，`SHA256SUMS`、ZIP CRC、ZIP 内程序集与构建标记核对通过。该批次交付汇总见 [verification-summary-v0.4.0.json](Documentation/verification-summary-v0.4.0.json)，上个 0.3.0 批次保留为 [verification-summary-v0.3.0.json](Documentation/verification-summary-v0.3.0.json)。本轮未执行实际安装器或在线升级验收，未发布到 GitHub。

## 历史：0.3.0 场景内同时标注验收

位置显示在轨道下方，速度显示在车旁，角度显示在杆的铰点附近。三种读数与图示同时呈现；标注为非交互元素，底部保留“重置”和统一说明入口。旧 `observation` 字段仅为存档兼容保留，不控制当前显示。

本轮 **175 项 Windows 实际交互检查通过**：第二章 800×600、1366×768 各 74 项，第一章 1366×768 回归 27 项。使用真实操作系统鼠标拖动与正常窗口关闭，通过只读遥测检查；最终会话均正常退出，运行异常列表为空。

| 检查范围 | 实际覆盖 |
| --- | --- |
| 同屏数值 | 三种读数同时可见；位置、速度及角度转换后的显示值与同一遥测帧的实际物理状态一致，单位、正负号与舍入正确 |
| 拖动与边界 | 真实鼠标向左右拖动，并覆盖左端不大于 `−2.1 m`、右端不小于 `+2.1 m` 的位置；标注跟随场景、保持窗内 |
| 标注与输入 | 三个标注均非按钮、不拾取鼠标；标注互不重叠、不遮住抓车中心；点击标注不切换观察量或重置实验 |
| 结束与重置 | 倒下时保留实际终帧与统一说明；没有额外提示条或轻推按钮；重置后读数回到零 |
| 章节与设置 | 章节切换不重置当前实验；统一说明按需展开；设置打开和关闭正确暂停、继续实验 |
| 换肤与重启 | 换肤返回保留原章节、说明和同一物理回合；退出后恢复第二章与说明，物理从竖直静止开始，三种标注全部显示 |

首轮小窗口检查在换肤返回的同帧遇到 UI 尚未完成布局、边界为零，执行至 45 项时停止。检查工具现仅等待元素可见且边界非零，最多 2 秒，再执行原有严格布局断言；完整重跑通过，未放宽读数或重叠检查。

18 个运行时文件、3 个 Editor 文件通过源码检查。实际构建日志 [build-20261123-003353.log](Logs/build-20261123-003353.log) 包含成功标记；程序集 SHA256 为 `0007d2eff799ec345ccc032eef22c445264fe18b0eb8761e1a81cdd1b9110c1d`。该批次汇总见 [verification-summary-v0.3.0.json](Documentation/verification-summary-v0.3.0.json)。当时没有实际安装或在线升级验收；此前的 74 项存储、46 项更新器与 19 组物理重放证据沿用，未重跑，也不计入上述 175 项界面检查。

## 历史：2026-11-23 界面精简验收

两章底部保留“重置”和说明入口，自动居中；第二章倒下后保留原主题和可选说明，不再创建额外提示条。实际读数、拖动与原位扶正的物理行为保持原实现。

本轮 **218 项 Windows 实际交互检查通过**：第二章 800×600、1366×768 各 60 项，第一章两种尺寸各 27 项，设置 800×600 回归 44 项。检查覆盖按钮移除、倒下后无提示条、原说明保留、数值、章节切换、设置和换肤返回。最终会话均正常退出，运行异常列表为空。800×600 第一章首次启动因窗口失焦停止输入，独立重跑后通过。

18 个运行时文件、3 个 Editor 文件通过源码检查。实际构建日志 [build-20261123-000917.log](Logs/build-20261123-000917.log) 包含成功标记；程序集 SHA256 为 `2b2077af601f90195e4d8460d76c70bb4857e4baf33e1f590761bb17b937780f`。本地安装器与便携包已重建，清单大小、SHA256、便携包完整性和程序集一致性验证通过；本轮未重复安装器执行或在线升级测试。

该历史批次汇总见 [verification-summary-2026-11-23-controls.json](Documentation/verification-summary-2026-11-23-controls.json)。当时沿用此前的 74 项存储、46 项更新器及 19 组独立物理重放结果，未在该批次重跑；物理模型与冻结参考文件哈希核对一致。当时的课程截图现由最新场景内标注截图替代。

## 历史：2026-11-22 第二章初版

以下为第二章初版的完整验收范围。之后将两章共用按钮“再试一次”改为“重置”，文案微调构建 `Logs/build-20261122-224855.log` 成功并确认预览；下列 190 项交互和产物哈希属于更早的完整验收批次，不能代替上方当前结果。当日汇总及 `labelOnlyFollowUp` 保留在 [verification-summary-2026-11-22.json](Documentation/verification-summary-2026-11-22.json)。

| 检查范围 | 已覆盖的行为 |
| --- | --- |
| 自由入口 | 顶部“1 · 感受平衡”“2 · 认识运动”可直接切换，无过关、计时或先读说明的门槛 |
| 共享实验 | 切换章节、观察卡片、展开或收起说明不重置小车、杆或回合计时；观察继续使用实际模型状态 |
| 位置 | 以轨道中央为 `0 m`，向右为正、向左为负；卡片和辅助标记与实际位置一致 |
| 速度 | 单位 `m/s`，符号表示方向，数值离零越远表示移动越快；与模型速度一致 |
| 角度 | `θ` 以度显示，竖直 `0°`，右倾为正、左倾为负；测量杆朝向，不能误作角速度 |
| 冻结终帧 | 倒下后保留最后状态并明确提示；非零速度读数代表冻结前终帧，不把画面冻结解释成零速静止 |
| 布局与引导 | 1366×768 和 800×600 中卡片、章节入口及底部操作可见；解释由“这些数怎么看？”按需展开，不强迫阅读 |
| 学习位置恢复 | 第二章所选观察项及说明状态可保存；退出重启恢复章节与选择，物理从竖直静止开始 |
| 课程中换肤 | 返回原第二章、原观察项与原说明；保留同一物理回合，编辑中正常退出也保留课程位置 |
| 存档升级 | v1 记录默认迁入第一章并保留原主题；v2 记录往返保留章节、观察项、说明；独立偏好不重写课程文件 |
| 错误与备份 | 非法章节、观察值及类型被拒绝；有效备份可恢复；读取和修复不丢弃坏文件原始内容 |

学习记录现在默认写出 schema **v2**，新增 `chapter`、`observation`、`observationExplanation`。v1 读取只在内存迁移，显式保存才写 v2；空进度归一到第一章默认值。开关与小车资料独立保存，不因迁移清空。旧 0.2.0 不能读取 v2，降级回读不属于支持范围。

本轮已通过 **190 项 Windows 真实界面检查**：第二章 1366×768 与 800×600 各 59 项，800×600 设置回归 44 项，1366×768 第一章回归 28 项。第二章的选择、说明、实际读数、章节切换、换肤返回及跨重启存档行为由 Player 检查覆盖。

独立存储检查 **74 项通过**，使用实际 C# 存储源码与文件系统，通过 .NET `JsonUtility` 适配器执行；它与 Player 的真实序列化检查分开统计。更新器 **46 项契约检查通过**，实际 GitHub 查询也成功：本地 0.3.0 高于公开的 0.2.0，返回 `UpToDate`，提示无需更新；该结果不表示 0.3.0 已公开发布。

源码检查覆盖 **18 个运行时文件、3 个 Editor 文件，零错误、零告警**。最终构建日志 [build-20261122-222248.log](Logs/build-20261122-222248.log) 包含 `CONTROLLAB_BUILD_OK` 且成功退出。实际 Player 程序集 SHA256 为 `6662270ac7a94932ec40b1df3295e6df16d691bebf738413244de746a4af654f`。独立 .NET 物理重放 **19 组通过，最大绝对误差为 0**；动力学未改，Unity Editor 数值验证未在本轮重复执行。

本地 0.3.0 安装器与完整便携 ZIP 已生成；安装器为 `ControlLab-Unity-Setup-0.3.0.exe`，大小 **25,665,441 字节**，与 `unity-update.json` 中的大小和 SHA256 一致。当前版本未上传、未发布，0.2.0 的 31 项历史在线升级结果不计入本轮。

| 本轮证据 | 文件 |
| --- | --- |
| 2026-11-22 验证汇总归档 | [verification-summary-2026-11-22.json](Documentation/verification-summary-2026-11-22.json) |
| 第二章 1366×768，59 项 | [chapter-two-1366x768/result.json](Logs/Verification/chapter-two-1366x768/result.json) |
| 第二章 800×600，59 项 | [chapter-two-800x600/result.json](Logs/Verification/chapter-two-800x600/result.json) |
| 设置回归 800×600，44 项 | [settings-800x600/result.json](Logs/Verification/settings-800x600/result.json) |
| 第一章回归 1366×768，28 项 | [player-1366x768/result.json](Logs/Verification/player-1366x768/result.json) |
| 存储迁移与章节恢复，74 项 | [chapter-two-progress-check/result.json](Logs/Verification/chapter-two-progress-check/result.json) |
| 更新器契约与实际 GitHub 查询 | [update-check/result.json](Logs/Verification/update-check/result.json) |
| 独立 .NET 物理重放 | [physics-verification-dotnet.json](Logs/Verification/physics-verification-dotnet.json) |

第二章截图位于 [标准窗口](Documentation/chapter-two.png)、[小窗口](Documentation/chapter-two-compact.png)、[角度观察](Documentation/chapter-two-angle.png)。

## 历史：0.2.0 正式发布与在线验收

[Unity 0.2.0 正式 Release](https://github.com/Herd1s/Control_study/releases/tag/unity-v0.2.0) 已发布，包含安装器、完整便携 ZIP、更新清单与校验文件。标签 `unity-v0.2.0` 对应源码提交 [`e1c53f2453671a85786068a30ddb5365818aefcb`](https://github.com/Herd1s/Control_study/commit/e1c53f2453671a85786068a30ddb5365818aefcb)。

发布后的真实界面在线更新流程 **31 项检查全部通过**。测试使用本地构建的 **0.1.1 专用低版本验证客户端**，内置本次更新器，从公开 GitHub 下载正式 0.2.0 安装包并完成实际升级；0.1.1 仅供验收，不是历史发行版本。公开摘要见 [online-update-verification.json](Documentation/online-update-verification.json)，完整本机证据见 [在线升级报告](Logs/Verification/online-update-20261122T140209744234Z/result.json)。下文保留的 `NoRelease` 是首次正式发布前的历史查询结果。

| 在线流程 | 实际结果 |
| --- | --- |
| 查询与下载 | 真实界面点击检查，公开 GitHub 返回 `Available`；点击下载进入 `Downloading`，文件大小与公开清单 SHA256 一致后进入 `Ready` |
| 安装交接 | 点击“安装并重新打开”后，应用保存资料并自行正常退出；测试没有发送关闭消息代替退出。实际下载的安装器确认旧进程关闭后替换程序，并自动启动新版 |
| 新版确认 | 真实 0.2.0 程序启动后生成 `last-update.json`，状态为 `confirmed-on-restart`，消耗待安装记录；程序集与正式发布构建一致 |
| 数据保留 | 学习记录、继续学习偏好、小车名字、照片和绘画保存内容逐字节一致；新版恢复原讲解和小车外观 |
| 再次检查与清理 | 新版再次查询公开 GitHub 得到 `UpToDate`；QA 程序通过原生卸载清理，隔离资料保留，日常学员资料未改变 |

三个受检查会话正常退出，运行异常列表为空，未强制终止。该结果与发布前的 237 项界面检查、35 项偏好检查、46 项更新契约和 22 项本地安装检查分别统计。

![专用低版本验证客户端发现正式 0.2.0 更新](Documentation/updates-available.png)

![正式安装包下载与校验完成，等待点击安装](Documentation/updates-ready.png)

![升级后的正式 0.2.0 再次检查，显示已是最新版本](Documentation/updates-current.png)

0.2.0 是首个 Unity 正式发行版。历史 Unity 0.1.0 原型没有本次应用内更新器，实际使用时需手动安装 0.2.0，后续更新才从软件内操作。本地以 0.1.0 为起点的安装器覆盖测试不表示历史 0.1.0 已经具备在线升级入口。

## 历史：0.2.0 设置与更新的验证范围

| 功能 | 本次需要核对的行为 |
| --- | --- |
| 设置布局与输入 | 800×600、1366×768 下三页与关于完整可操作；切换不需要滚动，遮罩阻挡背景输入，打开设置暂停实验，关闭后继续 |
| 偏好迁移 | 首次从旧 `learning-progress.json` 读取开关并创建独立 `app-preferences.json`；已有新偏好优先；损坏时使用有效备份并保留坏文件 |
| 保留课程 | 关闭再开启继续学习开关不修改课程位置；关闭后从首页退出不覆盖原第一章记录；重新开启并重启恢复原讲解 |
| 课程中换肤 | 编辑名字、车色、照片、涂鸦后直接回到原讲解；不进入 `Arriving`，小车位置、速度、杆角度与实验时间保持；编辑中正常退出也保存草稿并保留课程位置 |
| 重启语义 | 恢复学习页面及讲解，从竖直静止开始新的可操作实验；它与同次运行中换肤后保留原实验的行为分开验证 |
| GitHub 检查 | 打开设置不联网；点击检查后实际调用公开 API；无正式 Unity Release、已最新、发现新版本与网络/清单错误分别处理 |
| 下载与安装 | 下载可取消；大小、SHA256 和清单匹配后才允许安装；资料保存成功后退出，安装器等待旧进程关闭再替换程序并重新打开 |
| 安装包与资料 | `AppVersion.Current`、构建标记、程序集、安装器和更新清单一致；安装目录独立于资料目录；覆盖安装不删除学习位置和小车外观 |

`check_settings_windows.py` 使用 Windows 真实鼠标、Unicode 键盘、原生文件选择器和正常关闭消息，依次启动五个隔离 Player 会话。它使用真实旧格式资料作为迁移输入，通过只读遥测观察状态，不调用内部控制器修改课程或物理状态。照片使用工具生成的测试图片。

偏好存储检查在 .NET 下链接实际存储源码，用 `JsonUtility` 测试适配器核对文件迁移、开关变化、备份和写入失败；实际 Unity 序列化由 Player 的迁移、退出和重启检查补充。更新契约检查执行实际客户端与传输代码，安装器执行由捕获器代替；这些测试不会执行测试下载载荷，不能替代真正安装器验收。

真实 GitHub 检查单独记录，不将超时、限流、404 或校验失败计为成功。首次发布前，服务器没有符合要求的 Unity 正式版本，预期状态为 `NoRelease`，“尚无 Unity 正式安装包”当时是正常查询结果。0.2.0 发布后，同版本客户端的检查预期为 `UpToDate`；后续测试应按客户端与实际发布版本调整预期。

发布前已通过 237 项 Windows 实际交互检查：新设置 44×2 项、退出恢复 42×2 项、800×600 装扮回归 37 项、1366×768 第一章回归 28 项。各会话均正常退出，运行日志无异常。另有 35 项偏好存储、46 项更新器契约检查通过；当时实际 Unity 界面与独立客户端均成功查询 GitHub，结果为 `NoRelease`。这些记录不代替发布后的在线流程验收。

16 个运行时文件、3 个 Editor 文件通过源码检查，零错误、零告警；最终 Player 构建日志是 `Logs/build-20261122-214002.log`。独立 .NET 物理重放通过 19 组、3848 次操作，最大绝对误差为 0；物理模型未改，Unity Editor 数值验证未重复执行。Windows PowerShell 5.1 实际生成安装器与完整便携 ZIP，清单、文件 SHA256 和 ZIP 内程序集均核对一致。该版历史汇总见 [verification-summary-v0.2.0.json](Documentation/verification-summary-v0.2.0.json)。

以下是本轮证据入口：

实际安装与覆盖升级的 22 项检查全部通过：在独立目录安装 0.1.0，启动旧 Player 后运行 0.2.0 安装器，确认旧进程存活时不替换文件；正常退出后替换真实程序集、登记新版并自动打开新进程。含中文和空格的隔离资料目录被正确传递，学习进度、偏好、照片和绘画保存内容逐字节一致，新版“关于”显示 0.2.0，实验可操作。最后原生卸载清除了测试程序及注册项，保留测试资料，日常用户资料未变化。首轮清理断言曾早于 Inno 自删除完成；修正检查工具等待后置条件后，完整重跑通过，产品代码未因此修改。

上述安装与数据保留记录来自 0.2.0 发布前的本地验证：下载与校验错误路径通过契约测试，安装器等待、覆盖及重启通过真实安装验证。0.2.0 正式发布后，从 GitHub 下载正式安装包再完成升级的 31 项在线流程检查也已通过，独立证据见上方“0.2.0 正式发布与在线验收”。

| 证据 | 文件 |
| --- | --- |
| 800×600 新设置、迁移与换肤 | [settings-800x600/result.json](Logs/Verification/settings-800x600/result.json) |
| 1366×768 新设置、迁移与换肤及可选真实 GitHub 检查 | [settings-1366x768/result.json](Logs/Verification/settings-1366x768/result.json) |
| 独立偏好与课程记录检查 | [preferences-check/result.json](Logs/Verification/preferences-check/result.json) |
| GitHub 更新器契约及可选网络检查 | `Logs/Verification/update-check/` |
| 安装包、清单与便携包一致性 | [installer-package.json](Logs/Verification/installer-package.json) |
| 真实安装、覆盖、重启与卸载的 22 项检查 | [installer/result.json](Logs/Verification/installer-20261122T134833709532Z/result.json) |
| 安装器构建与验收方法 | [Windows 安装与发布](Packaging/Windows/README.md) |

本次修改不改变倒立摆动力学。后续学生 Python 编程、PID、强化学习和 TITA 尚未实现，本页结果不覆盖这些课程。

## 历史：已保留的完整功能验证

以下结果来自新设置接入之前的 Unity 6000.5.7f1、本机 Windows 环境。以下各节的“本轮”指该历史验证批次。源码检查、Editor 数值验证和独立 Player 交互测试分别记录，不能相互替代。

| 项目 | 本轮结果 |
| --- | --- |
| C# 源码类型检查 | 11 个运行时文件、3 个 Editor 文件；使用 Unity 自带 Roslyn 和参考程序集，零错误、零告警 |
| Unity 实际导入与构建 | 完整功能验证所用构建日志 `Logs/build-20261122-205419.log` 包含 `CONTROLLAB_BUILD_OK` 和成功退出记录；未见项目 C#、USS 或 shader 编译错误、告警 |
| Windows 发布目录 | `Builds/Windows/ControlLab Unity.exe` 与 `_Data`、Mono 运行库等完整输出已生成；实际测试运行独立 Player |
| Unity Editor 物理数值比对 | 沿用上一轮报告：19 组、3848 次操作；30784 个浮点字段和 19240 个生命周期字段检查通过；本轮模型未改，未重跑数值验证 |
| 数值误差 | 既有 Unity 6000.5.7f1 报告的最大绝对误差为 `1.865174681370263e-14`，低于容差 `1e-10` |
| 独立物理行为 | 沿用既有 7 组检查：初始竖直静止、显式 Euler、松手惯性、拒绝 NaN、1 N 持续 5 步、倒下与原位扶正、回合时限 |
| 800×600 设置与退出恢复 | 41 项检查全部通过；8 个 Player session 正常退出，无运行异常或强制终止 |
| 1366×768 设置与退出恢复 | 41 项检查全部通过；8 个 Player session 正常退出，无运行异常或强制终止 |
| 1366×768 装扮页 | 37 项检查全部通过；首次运行、重启两个 session 均退出 0，运行异常列表为空 |
| 800×600 装扮页 | 37 项检查全部通过；首次运行、重启两个 session 均退出 0，运行异常列表为空 |
| 1366×768 第一章回归 | 28 项检查全部通过；Player 退出码 0，`runtimeErrorLines` 为空 |
| 800×600 第一章回归 | 28 项检查全部通过；Player 退出码 0，`runtimeErrorLines` 为空 |
| 独立存储逻辑检查 | .NET 适配器下 28 项通过；与 Unity Player 的实际序列化验证分开统计 |
| 本轮交互总计 | 82 项设置与退出恢复 + 74 项装扮流程 + 56 项第一章回归，共 212 项通过 |
| 中文与材质 | 两种分辨率均识别到 `Microsoft YaHei UI`、主题与样式；第一章 22 个渲染对象的材质均使用受支持的 shader，截图中文字、按钮和场景正常显示 |

既有物理逐操作重放由 **Unity Editor 中的 `PhysicsVerification.Run`** 执行，使用退役前 Python `TeachingSimulation` 实际生成的参考数据。旧源码和环境清理后，冻结参考及其来源信息仍保留在 `Tools/PhysicsCheck/Fixtures`；重放不再调用 Python 模型。这不是独立 Player 中逐步重放全部数值的报告。独立 Player 的证据是下述真实窗口、鼠标输入、模型状态与运行日志检查。此前独立 .NET 9 验证的最大误差为 0，既有 Unity 运行时结果以 `physics-verification-unity.json` 为准。

本轮新增设置、退出进度与装扮草稿保存，未改倒立摆物理模型。`PendulumModel.cs` 的 SHA256 与既有 Unity 数值报告一致：`777dc0d730760352afdd531fe2ee839c922e08bb0acf35b29b2cc98e9bf21b77`。该报告生成于 `2026-11-22T10:24:26.8182105Z`，本轮核对哈希后沿用，没有重新执行 19 组数值重放。

## 历史：独立工程清理与验证范围

旧版 Python/Qt 应用工程和其开发环境已退役，Unity 保持独立目录结构。原先位于父工程 `logs/unity-prototype` 的证据迁入本工程 `Logs/Verification`。报告内部的旧绝对路径保留为生成时记录，文档导航使用迁移后的路径。

该次目录迁移后重新构建，并完成 69 项定向 UI 回归；没有重新执行全部 212 项完整功能检查。定向重跑的对应报告保留当时结果；如果同名报告后续被重跑覆盖，以报告时间为准。该批次发生在三分类设置接入前，不计入 0.2.0 的设置与更新验收。

| 独立验证 | 实际结果 |
| --- | --- |
| 源码检查 | 从 Unity 工程目录运行，11 个运行时文件、3 个 Editor 文件检查通过；输出在本工程 `Logs/Verification/source-check` |
| 独立 Windows 构建 | `Logs/build-20261122-211120.log` 包含 `CONTROLLAB_BUILD_OK`，构建成功；不依赖旧版 Python/Qt 工程或虚拟环境 |
| 800×600 设置与退出恢复 | 使用系统 Python，在新验证目录执行 41 项检查全部通过；8 个 Player session 正常退出，无运行异常或强制终止 |
| 1366×768 第一章回归 | 使用系统 Python，在新验证目录执行 28 项检查全部通过；Player 退出 0，无运行异常 |
| 迁移后 UI 总计 | 41 项设置与恢复 + 28 项第一章操作，共 69 项定向回归通过 |
| 冻结参考完整性 | 系统 Python 3.14 与标准库读取工程内 fixture，SHA256 与随附 manifest 一致；19 组、3848 个操作 |
| .NET 数值重放 | `Tools/Verify-Physics.ps1` 在新目录下使用 .NET 9.0.14 重放实际 C# 模型；19 组、3848 操作、30784 数值字段、19240 生命周期字段及 7 项不变量全部通过，最大误差 0 |

这次 .NET 重放生成于 `2026-11-22T13:16:13.3244570Z`，模型哈希仍与既有报告一致。它重新验证了 C# 模型对冻结参考的一致性，没有重新运行已退役的 Python 模型，也没有重新执行 Unity Editor 数值重放。

## 历史：原设置与退出进度检查

该版本设置位于装扮页和第一章右上角。“记住上次进度”默认开启，开关变化立即保存。正常退出或失去焦点时保存未完成的名字、车色、照片和涂鸦；页面和讲解切换也会保存学习位置。当时 `cart-profile.json` 保存装扮，`learning-progress.json` 同时保存设置和学习位置。0.2.0 已将开关迁出到独立 `app-preferences.json`，当前行为见本页首节。

800×600 与 1366×768 分别完成 41 项真实输入检查，合计 82 项通过。每种尺寸使用新的隔离资料目录，并依次启动、正常关闭 8 个 Player session；16 次退出均为 0，无运行异常或强制终止。测试通过 Win32 鼠标、Unicode 键盘与主窗口关闭消息操作软件；不调用内部控制器修改状态。

| 检查范围 | 实际操作与预期结果 |
| --- | --- |
| 默认设置与布局 | 新资料从装扮页开始，记住进度默认开启；首页和第一章都有设置入口；设置弹窗、开关与完成按钮无需滚动 |
| 开关保存 | 关闭开关并退出，重启仍为关闭；从第一章退出也返回装扮首页；小车名字、车色与涂鸦保留 |
| 未完成装扮 | 未点击“完成，进入第一章”也可正常退出；下一次打开恢复名字、车色和真实鼠标绘制的笔迹；名字输入框仍有焦点时退出也保存 |
| 第一章恢复 | 重新开启记住进度，选择“重力与力矩”后退出；重启直接进入第一章，并恢复展开的讲解与所选主题 |
| 物理状态 | 在运行中的实验退出，重启恢复学习位置，小车和杆从中央竖直静止开始，不恢复旧的速度、角度或拖动状态 |
| 设置期间交互 | 打开设置后物理时间与位置冻结，关闭后继续当前实验；遮罩阻挡底部“轻推一下”，不误启动背景实验 |
| 入场中退出 | 装扮完成、小车自动驶入期间退出，下一次直接进入准备好的第一章，保留装扮 |
| 损坏文件 | 进度主文件损坏且没有备份时进入可用的默认首页；有有效备份时恢复备份中的第一章和讲解；后续保存保留损坏文件原始字节 |
| 退出质量 | 每次正常关闭都检查进程退出码、运行日志和清理记录，必须退出 0、没有运行异常、没有强制终止 |

恢复的是当前原型中的页面与讲解位置，不是倒立摆正在运动的瞬间。设置弹窗本身不跨重启恢复。已验证正常窗口退出；进程被强制结束或断电时，尚未触发保存的装扮修改不属于本轮保证范围。

`LearningProgressStore` 另有 28 项独立存储逻辑检查，覆盖默认值、设置往返、有效备份、坏文件保留、旧记录缺少可选开关字段、未知版本/页面、类型错误、重复键、越界主题、无效 UTF-8、过大 JSON、写入失败及临时文件清理。该检查使用 .NET 9 和 `JsonUtility` 测试适配器，不能代替 Unity 的实际序列化；上表的跨 Player 退出、重启和坏文件恢复通过真实 Unity Player 验证，两组数量不混加。

## 历史：装扮首页与自动入场检查

1366×768 和 800×600 分别执行 37 项检查，合计 74 项全部通过。每次测试使用独立的 `--profile-directory`，照片由测试工具生成 96×48 PNG，不使用学生资料或私人照片；同一次测试的重启步骤复用该隔离目录。

| 检查范围 | 实际验证内容 |
| --- | --- |
| 首页与布局（8 项） | 新资料打开静止装扮页；客户区尺寸正确；名字、预设车色、自选车色、画布、照片与完成按钮分别完整可见 |
| 名字与颜色（4 项） | 真实键盘编辑名字；预设色改变车身；自选颜色打开本 Player 所属的原生对话框；取消后保留原车色 |
| 涂鸦编辑（4 项） | 鼠标笔迹产生像素与撤销记录；撤销恢复画布；清空移除绘画；重新绘制留下可保存内容 |
| 照片与独立图层（6 项） | 取消选图不添加照片；真实文件对话框导入测试 PNG；移除照片不改涂鸦；橡皮只擦绘画；撤销恢复被擦内容；取消替换照片保留两层 |
| 输入隔离（1 项） | 装扮编辑不抓取小车，也不启动倒立摆物理 |
| 自动入场（5 项） | 完成后进入 `Arriving`；小车经过连续的中间位置驶入；途中物理不运行；结束到达中央 `Lesson`；第一章从竖直静止状态开始 |
| 完成保存（3 项） | 名字与颜色写入隔离资料；照片与涂鸦分别保存为 PNG 图层 |
| 重启恢复（6 项） | 默认重启恢复第一章且不启动物理；点击“装扮小车”返回静止的装扮页；恢复名字、颜色、照片与绘画像素；保存图层的 PNG 字节 SHA256 保持一致 |

入场动画配置时长为 2.6 秒。800×600 与 1366×768 各记录了 51 个 `Arriving` 状态采样，小车呈现位置从约 `-1.65` 连续变化到 `0`，显示比例从 `2.2` 缩至 `1`，不是直接跳到中央。所有入场采样均为 `isRunning=false`、物理时间 `0`；此段是场景过渡，随后才进入可操作的倒立摆实验。

两个最终装扮报告均为 `passed: true`。共四个 Player session 的退出码均为 0，`runtimeErrorLines` 和 `nativeDialogDiagnostics` 均为空，未强制终止进程。

## 历史：第一章交互回归检查

两种窗口尺寸各自执行 28 项检查，共 56 项全部通过。原有 18 项检查保留并重新执行：

| 检查范围 | 实际验证内容 |
| --- | --- |
| 窗口与界面（6 项） | 客户区尺寸正确；三个按钮分别完整可见；中文字体、主题和样式可用；22 个渲染对象的材质 shader 受支持 |
| 初始与说明（3 项） | 初始杆竖直且静止；鼠标点击展开说明时不抓取小车；再次点击可收起说明 |
| 拖动与松手（3 项） | 抓取边缘时保留鼠标偏移、无跳变；实际鼠标拖动使小车移动；松手后保留速度和惯性 |
| 倒下与重试（3 项） | 倒下状态出现且轻推按钮禁用；重新抓取后在受边界约束的当前位置扶正；“再试一次”返回中央竖直静止 |
| 外扰与失焦（3 项） | 轻推按钮产生真实物理扰动；失焦前确认正在抓取；失去焦点后解除抓取 |

既有讲解功能的 10 项检查在两个尺寸下均重新通过：

| 项目 | 实际验证内容 |
| --- | --- |
| 1. 讲解布局 | 展开讲解后用顶部卡片替代主标题，卡片不遮挡竖直杆；800×600 下卡片底部为 208 px，杆顶为约 228.06 px |
| 2. 静止时的动量 | 小车静止时隐藏蓝色动量方向箭头 |
| 3. 动量主题入口 | “动量与惯性”标签完整位于讲解卡片内 |
| 4. 重力主题入口 | “重力与力矩”标签完整位于讲解卡片内 |
| 5. 接住主题入口 | “怎样接住”标签完整位于讲解卡片内 |
| 6. 重力方向 | 切换到重力主题，橙色重力箭头显示且竖直向下 |
| 7. 自由浏览 | 切换到“怎样接住”不会启动实验或要求先完成其他主题 |
| 8. 收起讲解 | 收起卡片后恢复主标题 |
| 9. 真实拖动中的动量 | Windows 鼠标拖动小车时，蓝色箭头方向与模型速度方向一致 |
| 10. 倾斜时的重力 | 杆倾斜后，重力箭头仍保持世界坐标竖直向下，不随杆一起转动 |

输入由 Windows OS 鼠标事件产生，测试工具读取 Player 中的模型与 UI 状态作断言。两个最终 `result.json` 均记录 `passed: true`、`playerExitCode: 0`、`runtimeErrorLines: []`。

## 历史：实际导入和运行中修复的问题

- 将 `PanelSettings` 保存为资源资产，再在运行时实例化，以保留 Player 所需的 ICU 和文字渲染资源引用。
- 保留动态系统字体的原始 `font.name`，不再改为自定义名称，避免文字系统无法按字体家族定位系统字形。
- 将 USS 两处按压缩放值从 `.97 .97` 改为 `0.97 0.97`，消除实际导入时的解析告警。

以上修复后重新构建并重跑两种分辨率的 Player 检查。早期 Qt 窗口抓屏曾返回重复的缓存画面；最终取证已改为 Unity `ScreenCapture`，重新生成初始、说明展开、倒下和重置截图，并确认内容随状态变化。旧的 `failure.png` 不是最终验收依据。

讲解卡保持在画面顶部，在展开时替代主标题，保留小车与杆的完整观察区域。蓝色箭头只表达小车动量方向；橙色质心标记与重力箭头帮助观察重力及力矩。三个主题可以随时切换，不增加必做步骤；箭头由实际模型状态驱动，不改变动力学。

上一轮装扮测试首次选图未完成，原因是测试工具使用 `WM_SETTEXT` 写原生文件名控件，没有正确完成文件对话框的输入流程。工具已改用 `Alt+N` 聚焦文件名、实际 Unicode 键盘输入路径并确认打开，随后两种尺寸均真实选图成功。失败清理也改为先取消原生对话框、等待 Unity 恢复写入状态，再关闭主窗口，避免原生模态调用尚未返回时同时关闭 Player；此前由测试清理造成的异常退出不作为普通应用运行失败的结论。

本轮设置测试补充等待讲解卡完成布局后再点击主题，消除了固定短延时下控件尺寸仍为零的测试竞态。QA 专用 `RuntimeProbe` 的状态文件原子替换曾遇到一次短暂的文件占用；现改为下一次写入重试，连续 3 次 I/O 失败才记录告警，成功后清零。读取活动快照仍使用支持 `FILE_SHARE_DELETE` 的句柄。此修复仅作用于带 QA 参数的遥测，不改变学习进度与小车资料的保存规则；普通启动不启用遥测。

## 历史结果文件与截图

以下路径相对于 Unity 工程根目录。日志和测试截图已统一移入本工程 `Logs/Verification`，是被 Git 忽略的本机生成产物；仅检出源码时不会自动获得这些报告。冻结物理参考位于随源码保存的 `Tools/PhysicsCheck/Fixtures`。

| 证据 | 文件 |
| --- | --- |
| 独立工程最新构建日志 | [build-20261122-211120.log](Logs/build-20261122-211120.log) |
| 完整功能验证构建日志 | [build-20261122-205419.log](Logs/build-20261122-205419.log) |
| 源码检查及 SHA256 | [source-check/result.json](Logs/Verification/source-check/result.json) |
| 800×600 设置与退出进度结果 | [progress-800x600/result.json](Logs/Verification/progress-800x600/result.json) |
| 1366×768 设置与退出进度结果 | [progress-1366x768/result.json](Logs/Verification/progress-1366x768/result.json) |
| 独立存储逻辑检查（.NET 测试适配器） | [progress-store-check/result.json](Logs/Verification/progress-store-check/result.json) |
| 独立工程冻结参考完整性 | [frozen-reference-check.json](Logs/Verification/frozen-reference-check.json) |
| 独立工程 .NET 数值重放 | [physics-verification-dotnet.json](Logs/Verification/physics-verification-dotnet.json) |
| Unity Editor 数值验证（模型哈希一致，沿用既有报告） | [physics-verification-unity.json](Logs/Verification/physics-verification-unity.json) |
| 1366×768 装扮、入场与恢复结果 | [studio-1366x768/result.json](Logs/Verification/studio-1366x768/result.json) |
| 800×600 装扮、入场与恢复结果 | [studio-800x600/result.json](Logs/Verification/studio-800x600/result.json) |
| 1366×768 第一章回归结果 | [player-1366x768/result.json](Logs/Verification/player-1366x768/result.json) |
| 800×600 第一章回归结果 | [player-800x600/result.json](Logs/Verification/player-800x600/result.json) |

800×600：设置弹窗完整显示开关、说明与完成按钮，背景操作已禁用。

![800×600 记住上次进度设置](Logs/Verification/progress-800x600/settings-studio.png)

800×600：重启后恢复第一章与“重力与力矩”讲解，小车保留涂鸦，杆从竖直静止开始。

![800×600 恢复学习位置](Logs/Verification/progress-800x600/lesson-resumed.png)

800×600：初始装扮首页，画布与完成入口无需滚动即可使用。

![800×600 装扮首页](Logs/Verification/studio-800x600/studio-initial.png)

1366×768：修改名字和车色，导入测试图片并叠加白色涂鸦；预览小车同步显示合成外观。

![1366×768 装扮完成预览](Logs/Verification/studio-1366x768/studio-customized.png)

本轮装扮测试中的 `lesson-after-arrival.png` 已等待第一章文字淡入完成后再捕获；下面的第一章截图同样来自界面稳定后的回归测试。

1366×768：动量主题展开，三个主题标签与底部操作完整显示；小车静止时不显示动量箭头。

![1366×768 说明展开](Logs/Verification/player-1366x768/explanation.png)

800×600：重力主题显示橙色质心及竖直重力箭头，顶部讲解卡未遮挡杆。

![800×600 重力主题](Logs/Verification/player-800x600/gravity.png)

## 复现方法

以下命令均从 `unity-prototype` 工程根目录运行，不依赖已删除的旧版 `.venv` 或 `src`。源码检查使用 Unity 自带编译器，**不会启动 Unity Editor，也不会构建 Player**：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Source.ps1
```

冻结参考的来源、哈希和重放方法见 [Tools/PhysicsCheck/README.md](Tools/PhysicsCheck/README.md)。使用系统 Python 校验冻结文件，再由 .NET SDK 重放实际 C# 模型：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Verify-Physics.ps1
```

也可以在 Unity 菜单选择 **ControlLab → Verify Physics Against Frozen Reference**，或批处理执行 `ControlLab.UnityPrototype.PhysicsVerification.Run`。该操作读取同一冻结参考并产生新的 Unity Editor 数值报告，不重新生成已退役 Python 模型的结果。

关闭正在使用该工程的 Unity Editor 和 Player 后，从 Unity 工程根目录构建 Windows Player：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-Windows.ps1
```

随后使用已安装的系统 Python 执行真实窗口测试。四个工具仅使用 Python 标准库，不需要旧虚拟环境、PySide6、Gymnasium 或强化学习依赖。测试会移动鼠标并切换窗口焦点，执行时保持桌面可用：

```powershell
python .\Tools\check_settings_windows.py --width 1366 --height 768 --check-github --expect-update-state UpToDate
python .\Tools\check_settings_windows.py --width 800 --height 600
python .\Tools\check_progress_windows.py --width 1366 --height 768
python .\Tools\check_progress_windows.py --width 800 --height 600
python .\Tools\check_studio_windows.py --width 1366 --height 768
python .\Tools\check_studio_windows.py --width 800 --height 600
python .\Tools\check_player_windows.py --width 1366 --height 768
python .\Tools\check_player_windows.py --width 800 --height 600
```

四个工具每次创建新的隔离资料目录，必须串行运行，避免争抢鼠标和窗口焦点。设置与装扮工具在测试内部重启 Player；装扮工具会验证默认恢复第一章后仍可返回装扮修改。第一章回归工具通过界面点击“完成，进入第一章”，等待入场完成后再执行原有检查。`UpToDate` 表示公开发布没有比当前客户端更高的版本；本地 0.3.0 查询公开 0.2.0 也可得到该状态，不能据此宣称 0.3.0 已发布。仓库有更高版本时，将预期调整为 `Available`；仅无符合条件的公开 Unity 版本时使用 `NoRelease`。省略 `--check-github` 只运行本地界面检查，不算完成网络验证。

偏好及更新器独立检查需要 .NET SDK，不启动 Unity，也不操作桌面：

```powershell
dotnet run --project .\Tools\PreferencesCheck\PreferencesCheck.csproj --configuration Release -- .\Logs\Verification\preferences-check
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Updates.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\Check-Updates.ps1 -Live
```

最后一条额外检查真实 GitHub API，并独立记录网络结果，不下载真实安装包。安装器生成、隔离安装、覆盖升级和安装后的启动检查按 [Windows 安装与发布](Packaging/Windows/README.md) 执行；这些步骤与更新器模拟测试分开记录。构建脚本不自动上传或发布。

## 尚未覆盖的范围

- 其他电脑、显卡、系统缩放和系统字体组合的兼容性。
- 第 7～8 章奖励／策略学习、PPO、Isaac Lab、TITA 实机及其他后续课程；本轮第 5～6 章的验收不构成这些任务已完成的证明。
- 本轮实际安装器运行、缺失 WebView2 Runtime 的安装和 GitHub 下载升级完整链路；包内容核验不代替这些操作。
