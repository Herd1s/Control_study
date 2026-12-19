# ControlLab · 小车与倒立摆

把小车推向右边，再向左施力。短短一瞬间，橙色的推力箭头已经朝左，蓝色的速度箭头还朝右。**车明明还在往右走，为什么已经开始减速？** 这是 ControlLab 第三章可以亲手做的实验。

ControlLab 是面向初学者的 Windows 教学软件。从鼠标接杆到 Python 控制小车，可以跟着提示逐关体验，也可以随时点击顶部的关卡名称自由选课。

**0.12.2 本地预览**

第 6、7 关的杆倒下后会继续摆动。试试把推力设为零，观察[完整的 10 秒角度曲线](unity-prototype/Documentation/balance-swing-zero.png)。

第 4～7 关从各自的第一节开始，再逐步写代码。试着把[位置和速度两环串起来](unity-prototype/Documentation/chapter5-inner.png)，再用[两组 PD 接住杆并回中](unity-prototype/Documentation/chapter6-sum.png)。到第 7 关，看看[对稳杆和用力的不同偏好](unity-prototype/Documentation/chapter7-weights.png)怎样影响 LQR。

[课程目录](unity-prototype/Documentation/chapter8-preview.png)已为第 8 关「强化学习」预留位置。当前可玩七关，训练功能尚未开放。

[第三关回中实录](unity-prototype/Documentation/spring-slider.mp4) · [第四关读写](unity-prototype/Documentation/speed-entry-intro.png) · [固定推力](unity-prototype/Documentation/speed-entry-constant.png) · [比例反馈](unity-prototype/Documentation/speed-entry-p.png)

想试试调参，先在第四关「我的代码」中选「对比」里的纯 P 试跑，把增益从 4 换成 30。第四关的 Python 推力不再限幅。看一看速度振荡时，车会不会掉头。第五关比对位置和速度，第六关看看减小阻尼后杆还能站多久。试跑会保留自己的 Python 草稿。[查看实测曲线和解释](unity-prototype/Documentation/GAIN_ANALYSIS.md)

![第一关完成后，可以继续练习或进入下一关](unity-prototype/Documentation/journey-clear.png)

## 从哪里开始

[先看一遍过关动画](unity-prototype/Documentation/first-to-second.mp4)

已有本地构建时，双击 [Start-Prototype.cmd](unity-prototype/Start-Prototype.cmd) 启动。首次打开可以给车取名、选颜色、贴照片或涂鸦。完成后，小车会从左侧驶到中央。

**第一次拖动车身，让小车实际移动至少 4 厘米，再松手。** 哪怕杆倒了，也算完成第一关。短暂提示后，第二关从车静止、杆竖直的状态开始。想留在第一关，点「继续练习」或再抓住小车即可。以后回来练习时不会自动跳转。

第 2～6 关达成目标后，「下一关」会亮起，等你自己点击再换课。想先看后面的内容，也可以随时点「下一关」。第 7 关可回顾课程。[查看第二关](unity-prototype/Documentation/journey-second.png) · [查看自由选课菜单](unity-prototype/Documentation/chapter8-preview.png)

## 从拖动滑块到写第一行推力指令

第三关按住滑块施力，松手回中。第四关从 `return 0.8` 开始。改一下目标，看看车为什么没有跟着调头。每次遇到新问题，先拖动一个系数试算，再用 Python 验证。最后把三项推力合起来，就得到了 PID 公式。

[为什么加积分](unity-prototype/Documentation/speed-why-i.png) · [三项合成推力](unity-prototype/Documentation/speed-pid-sum.png) · [拖动 Kp 对比车速](unity-prototype/Documentation/speed-curve-kp10.png) · [查看练习与公式](unity-prototype/Documentation/COURSE_GUIDE.md)

## 先试一次反向推车

选「3 · 推力与速度」，把滑块拖到约 +0.8 N 并按住，等速度接近 +1 m/s，再松手滑行或把推力调向左边，就能点亮这一关。手动推车和第四关速度 PID 共用同一个电机模型，可以直接比较两种方法。

也可以点「看演示」。小车从静止出发，前 3 秒向右推 +1.6 N，第 3～6 秒改为 −0.8 N，最后 4 秒撤力滑行。10 秒后演示结束，车若还在动，会靠阻力继续减速。只看演示不会点亮关卡。[0.8.0 教学录像](unity-prototype/Documentation/force-in-motion.mp4)可供老师课前预览。

演示中随时拖动滑块就能接手。打开课程菜单会暂停演示，关闭后接着看。点「撤力」或「结束演示」可提前撤掉推力，点「重置」则直接回到静止状态。

使用已打包的 Windows 版时，学生电脑无需安装 Unity、Python 或 Node.js。第 4～7 章的编辑器使用 Microsoft Edge WebView2 Runtime。若本机缺少这个组件，安装器需联网补齐。Python 与课程资源随软件提供。

已发布的安装包见 [GitHub Releases](https://github.com/Herd1s/Control_study/releases)。本页介绍的是 0.12.2 源码预览，已发布版本的课程可能有所不同。首次从源码运行，请先按[构建说明](unity-prototype/README.md)生成 Windows 版。

## 七个可以自由尝试的实验

| 课程 | 试一试 |
| --- | --- |
| 1 · 感受平衡 | 鼠标拖住车，试着接住向一边倒的杆 |
| 2 · 认识运动 | 再拖动车身，观察位置、速度和倾角，松开后记录完成 |
| 3 · 推力与速度 | 调节 −6 到 +6 N 的推力，比较撤力滑行和反向减速 |
| 4 · 速度 PID | 在软件里写 Python，让实际速度跟上一个非零目标速度 |
| 5 · 控制位置 | 选一个偏离中央的停车点，让小车在目标附近停稳 |
| 6 · 让杆站稳 | 选起始倾角，用角度 PD 和位置反馈保持平衡 10 秒 |
| 7 · LQR 状态反馈 | 从同一倾角出发，比较不同控制器的回正时间和小车位移 |

在第三章，视角跟着小车移动，车轮和轨道刻度反映行驶方向。松手时推力指令归零，滑块平滑回中，车还会滑行。想保持恒力可用方向键微调，点「撤力」归零。可对照 0.8.0 教学截图中的[反向推车](unity-prototype/Documentation/force-braking.png)和[撤力滑行](unity-prototype/Documentation/force-coasting.png)。到了第 4～6 章，滑块分别设置目标速度、停车位置和起始倾角。代码的输出始终是推力，橙色箭头显示电机此刻实际产生的力。

软件使用 **v6 学习记录**，兼容 v1～v5。已点亮的关卡单独保存在 `lesson-badges.json`。四个编程章节独立保存草稿。重新打开可继续上次的课程，代码由学员主动运行。可在「设置」里管理进度、装扮与软件更新。

## 备课与开发

- [课程指南](unity-prototype/Documentation/COURSE_GUIDE.md)提供一分钟体验、逐章实验、Python 小例子、45 分钟带课方案和六周自学安排。
- [使用与开发说明](unity-prototype/README.md)介绍操作、单位、仿真参数、存档和构建方式。
- [验证记录](unity-prototype/VALIDATION.md)列出各版本的验证范围与复跑方法。
- [Windows 安装与发布说明](unity-prototype/Packaging/Windows/README.md)介绍如何为[项目仓库](https://github.com/Herd1s/Control_study)准备软件内更新所需的发行文件。

开发者可以用 VS Code 打开 [ControlLab.code-workspace](ControlLab.code-workspace)，或用 [Open-Unity.cmd](unity-prototype/Open-Unity.cmd) 打开 Unity **6000.5.7f1** 工程。前 3 章可以在 Editor 预览，第 4～6 章嵌入式 Python 编辑器需要 Windows 构建。

当前软件提供第 1～7 章。奖励设计与强化学习训练仍在规划中。课程采用二维教学模型，参数未经 TITA 实机标定。后续衔接 PPO、Isaac Lab 和 TITA 的学习方向见课程指南。
