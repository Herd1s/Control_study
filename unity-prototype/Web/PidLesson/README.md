# 本地 Python 课程编辑器

ControlLab Unity 第 4～7 章共用此编辑器。Monaco 提供 Python 编辑界面，Pyodide 在独立 Worker 中执行真实控制器。Unity 负责物理模型、每步调度、课程切换与磁盘草稿。

## 第 4～7 关的教学流程

同一套 [小节导航和编辑器](src/speed-practice.js)承载四关。首节用 `intro` 标记，主程序用 `free` 标记。每份存档在新版中第一次进入一关会先显示首节，有效书签只在该关的 `introSeen` 为真时生效。关闭进度恢复或没有有效书签时显示首节。进入小节不会运行程序。

| 关卡 | 从左到右的小节 | 独立保存的 Python 练习 |
| --- | --- | --- |
| 4 | 读写、恒力、P、PI、PID、公式 | `constant`、`p`、`pi`、`pid` |
| 5 | 读写、距离、双环、串级、总结 | `positionP`、`speedP`、`positionPID` |
| 6 | 读写、角度、阻尼、回中、总结 | `angleP`、`anglePD`、`doublePD` |
| 7 | 目标、状态、代价、反馈、总结 | `lqr` |

[第四关的推导](src/speed-reason.js)和[第 5～7 关的算例](src/control-courses.js)都使用固定示例读数。调节滑块不会改写主草稿。切换到下一页时暂停当前实验。点「试写」后可以修改并执行各自的例题，点「我的代码」查看当前关的主草稿，主草稿上方保留全部小节入口。第 8 关只在 Unity 目录预告，无编辑器上下文。

教学代码见 [speed-practice.js](src/speed-practice.js)。第四关让你观察任意大小的推力指令。恒力、P、PI、PID 练习和「我的代码」的默认示例都不限制推力，也不会在 6 N 处冻结积分。

0.11.7 的「看曲线」在每次滑块触发 `input` 时用 [simulateSpeed](src/pid-formula-model.js) 从静止重算 301 个采样点。[曲线绘制](src/speed-plot.js)用相同的纵轴展示目标速度、默认响应和新响应。拖动时间轴仅改变取样位置。速度图解和 Python 示例都对实际速度求差。第六关直接讲解两组 PD，不再自动弹出速度图。

在 Unity 工程根目录运行 `python -B Tools/check_pid_formula_model.py`，可逐拍对照 JS 与 C# 的速度、误差、累计值、速度变化率、三项推力、指令及电机输出。浏览器专项见 [speed-curve-browser-check.cjs](scripts/speed-curve-browser-check.cjs)。

## 构建与资源

在此目录执行：

```powershell
npm ci
npm run build
```

产物进入 Unity 的 `Assets/StreamingAssets/PidLesson`，共 **25 个文件**，不包括 `asset-manifest.json` 自身和 Unity `.meta`。清单记录每个文件的大小、SHA-256 与固定依赖版本。

| 依赖 | 版本 | 用途 |
| --- | --- | --- |
| Monaco Editor | 0.57.0 | Python 编辑、高亮、缩进与错误标记 |
| Pyodide | 314.0.8 | Worker 内的 Python/WebAssembly 运行时 |

浏览器从宿主随机 loopback 地址读取所有文件，无 CDN 依赖，不自动安装 NumPy 等第三方包。学生无需系统 Python 或 Node.js。Windows Player 还需 WebView2 Runtime；缺失时安装器使用微软 Bootstrapper 联网补齐，不能把课程本地运行称为首次安装完全离线。

第三方许可位于 `licenses/` 与生成资源的 `licenses/`。原生 WebView2 宿主的构建与许可见 [Tools/WebViewHost](../../Tools/WebViewHost/README.md)。

## 各关控制器

| 章节 | 函数 | 输入单位 | 输出 |
| --- | --- | --- | --- |
| 4 · 编写 PID | `control(target, actual, dt)` | m/s、m/s、s | 期望推力 N |
| 5 · 控制位置 | `control(target, position, velocity, dt)` | m、m、m/s、s | 期望推力 N |
| 6 · 让杆站稳 | `control(target, position, velocity, angle, angular_velocity, dt)` | m、m、m/s、rad、rad/s、s | 期望推力 N |
| 7 · LQR | `control(target, position, velocity, angle, angular_velocity, applied_force, pending_force_0, pending_force_1, dt)` | m、m、m/s、rad、rad/s、N、N、N、s | 期望推力 N |

真实示例分别为 [default_pid.py](public/default_pid.py)、[default_position.py](public/default_position.py)、[default_balance.py](public/default_balance.py)、[default_lqr.py](public/default_lqr.py)。构建时将同一文件复制到 StreamingAssets。“恢复示例”按当前章节选取，不混用草稿。

第 5 章先由位置误差形成限幅至 ±1 m/s 的速度目标，再使用 4、2、0.1 的速度 PID。第 6 章默认使用慢位置反馈与角度 PD，积分项为零；`target=0 m`，正角度向右倾。Python 接收弧度，Unity 读数显示度。

每次执行只返回这一拍的有限数值。布尔值、字符串、None、NaN、Infinity 等不能当推力。第四关可以写 `return 1000` 或 `return -1000`，Worker 会将指令原样传给宿主。自写代码中的限幅逻辑仍然生效。第五至七关保留 ±6 N 限幅。指令经 40 ms 延迟后，电机以 120 ms 的时间常数逐渐响应。模型方程见 [电机说明](../../Documentation/PID_MOTOR_MODEL.md)和 [平衡检查说明](../../Tools/BalanceCheck/README.md)。

## 消息上下文

原生桥为 `window.chrome.webview`，消息内容为 JSON 字符串。每条课程消息携带整数 `lesson`（4～7）和 `revision`。宿主切课时递增 revision。首次 `ready` 由默认网页上下文发出，宿主随后用 `init` 指定真实当前课程和草稿。

课程、revision、runId 与 stepId 分别解决切课、重载、重跑和每步计算的迟到回包问题。旧上下文不写入当前草稿，也不驱动当前模型。历史无上下文的第 4 章消息只在初始 `lesson=4, revision=0` 时兼容，不延伸到新课程。

### 网页发送给宿主

| type | 主要字段 | 含义 |
| --- | --- | --- |
| `ready` | 无额外字段 | DOM 可接收初始课程；Python 可能仍在加载 |
| `lessonReady` | 当前 lesson/revision | 课程与草稿已切换，不等于 Python 已加载 |
| `draft` | code | 已初始化后的每次编辑立即发送，宿主合并写盘 |
| `flushed` | requestId, code | 指定确认请求的正式草稿快照，即使正在做代码练习也始终发送主模型 |
| `practicePage` | exercise | 当前关的小节键，由 PidPracticeState.IsPage 按关校验。只有上表所列的练习可提交代码 |
| `practiceDraft` | exercise, code | 独立练习内容。编辑后等待 250 ms，运行、换页或宿主 flush 时立即发送 |
| `practice` | exercise, code | 运行本章当前代码练习 |
| `run` | code | 学员主动要求运行；网页自身不跳过宿主启动物理 |
| `trial` | preset | 点击“对比”中的选项后，请宿主运行指定的内置示例 |
| `stop` | 无额外字段 | 学员主动停止 |
| `compiled` | runId | 本次代码已加载且 control 可调用 |
| `force` | runId, stepId, force | 本步期望推力 N |
| `error` | runId, message, line | Python 编译、执行、返回值或超时错误 |
| `ui` | editorReady, exercise, runtimeState, status, rects, width, height, devicePixelRatio | 报告正在显示的小节、运行和布局信息。宿主按关确认 intro 页面实际可见 |

### 宿主发送给网页

| type | 主要字段 | 含义 |
| --- | --- | --- |
| `init` / `lesson` | lesson, revision, code, example, title, description, practiceState | 每章传入 introSeen、page 和本章的独立练习内容。仅当 introSeen 为布尔值 true 时才恢复上次页面 |
| `flush` | requestId | 切课或退出前要求最后一笔代码快照 |
| `compile` | runId, code, preset, exercise | 启动新的 Python 全局上下文。preset 标识试跑，exercise 标识练习，二者均为空时运行主稿 |
| `step` | runId, stepId, target, dt 与章节状态 | 计算当前控制步 |
| `stop` | runId | 停止对应运行；传旧运行的 ID，不能传宿主已递增的新 ID |
| `reset` | 无额外字段 | 重建运行上下文，保留编辑器文本 |
| `state` | running, status, resetTrial | 显示运行状态。仅当 resetTrial 为 true 时清除试跑标记 |
| `hostError` | message, line | 显示宿主错误，停止并保留可编辑草稿 |

第 4 章 step 使用 `actual`，第 5 章使用 `position, velocity`，第 6 章再加 `angle, angularVelocity`。Worker 将最后一个名称按约定传给 Python 的 `angular_velocity` 参数。数值必须有限且 `dt>0`。

同一个 run 的 stepId 必须递增，宿主必须等上一条 force 返回后再发下一步。新 compile 清除 Python 全局状态；课程变更重建 Worker。首次初始化不会擅自发送默认草稿覆盖保存内容；空字符串是有效空稿，与“没有保存草稿”不同。

## 编辑与对比

运行途中编辑 Python，会继续用上次提交的代码计算推力。撤销到该版本后，“修改尚未运行”自动消失。点“重新运行”或按 Ctrl+Enter 提交当前草稿。

“对比”菜单只在选择参数后启动试跑。Unity 根据当前关卡与 preset 从内置示例生成代码，编辑器仍然显示并保存学员草稿。停止后保留试跑参数，便于阅读冻结的曲线。点“运行草稿”即可回到自己的控制器。

| 课程 | preset | 试跑条件 |
| --- | --- | --- |
| 速度 | p4、p10、p30 | 目标 1 m/s，Kp 分别为 4、10、30，Ki 和 Kd 均为 0 |
| 位置 | p4、p10、p30、outer10 | 目标 1 m。前三项内环 Kp 为 4、10、30，外环为 1。最后一项内外环均为 10。内环 Ki = 2，Kd = 0.1 |
| 倒立摆 | normal、weak | 从 5° 开始，角速度反馈系数分别为 15 和 5 |

用下文相同的模拟桥和构建资源，在新页面执行 `scripts/trial-browser-check.cjs` 可检查试跑、编辑、撤销、切课和草稿隔离。该专项只验证网页和 Python Worker，Unity 端的参数替换与动力学需独立验证。

## 保存、暂停与错误恢复

每章草稿最多 64 KiB UTF-8，宿主分别写 `pid-controller.py`、`position-controller.py`、`balance-controller.py`，网页不把 localStorage 当第二套存档。

课程切换先发 flush，收到相同课程、revision、requestId 的 flushed 后保存，再切换；退出也获取最后快照。“停止”“恢复示例”和页面隐藏时会补发草稿。“恢复示例”只替换当前章节的代码并停止，不自动运行。

每次 compile 预算 2,500 ms，每次 step 预算 1,000 ms。超时由主线程终止 Worker 并准备新 Worker，编辑器仍可操作。语法和运行异常会显示错误行、行标记及可点击位置；改好后可再次运行。超时预算用于避免学习代码卡住界面，不是物理延迟，也不构成任意恶意代码的完整安全沙箱。

Unity 的设置、讲解、课程菜单和换肤临时暂停模型，保留同轮状态；返回继续。点击“停止”冻结最后状态；下一次“运行／重新运行”重新开始。曲线 10 秒／2 秒切换只改显示，不改 Python 计算或原始样本。

## 本轮浏览器检查与复现

原有 69 项包括初始化保护、中文草稿、按章默认代码、课程／revision／runId／stepId 隔离、三种 Python 签名、真实数值、错误恢复、停止与超时、紧凑布局及离线资源。模拟桥阻断非 loopback 请求。新增专项在 322×399 窗口检查全部九个试跑选项。

先运行 `node scripts/serve-built.mjs` 并记录输出的随机本机 URL。使用 Playwright CLI 打开空白页，通过 `run-code --filename scripts/browser-setup.cjs` 装入模拟桥，再导航到该 URL、获取 snapshot。

在独立页面执行 `scripts/chapters-browser-check.cjs` 和 `scripts/controllers-browser-check.cjs`，分别保存 `window.__chapterChecks` 和 `window.__controllerChecks`，检查逐页布局、输入范围以及四章的实际 Python 计算。

在新页面执行 `scripts/intro-browser-check.cjs`，保存 `window.__introChecks`。检查覆盖旧档案、自定义代码、空稿、显式未看标记、首屏实际显示、任意跳转、再访恢复和草稿隔离。

另开一页执行 `scripts/reason-browser-check.cjs`，保存 `window.__reasonChecks`。检查每项的系数、推力符号、入口、返回、保存小节和 18 种窗口尺寸下的布局。`scripts/practice-browser-check.cjs` 还会把一组预设车速按顺序传给内置 PID 练习，验证第 23 拍是否得到推导中的 0.70 N。测试数据用于检验控制器计算，独立于 Unity 物理模型。

重新加载后，执行 `scripts/browser-check.cjs` 的 42 项基线并保存 `window.__verification`，再执行 `scripts/curriculum-browser-check.cjs` 的 27 项课程检查并保存 `window.__curriculumVerification`。在新页面分别执行 `scripts/trial-browser-check.cjs`、`scripts/practice-browser-check.cjs` 和 `scripts/force-range-browser-check.cjs`，将 `window.__trialVerification`、`window.__practiceChecks` 和 `window.__forceRange` 与前三组结果合并。代码练习截图覆盖 322×399、402×498、610×649 三种编辑区大小。

推力检查覆盖第四关各练习和「我的代码」返回 ±1000 N、默认 PID 持续积分、自写草稿保留以及第五到七关示例限幅。浏览器模拟宿主按预设修改系数的过程，实际预设生成和电机响应由 Unity 端另行验证。

检查脚本和开发报告不进入安装包。每次改动代码或默认示例都要重新构建资源，再运行相关检查；不要复用旧报告证明新产物已经通过。
