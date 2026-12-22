给同学们引入大学竞赛里一个很重要的控制方法，希望对你有所帮助

# <img src="unity-prototype/Assets/ControlLab/Resources/ControlLabIcon.png" width="48" height="48" align="absmiddle" alt=""> ControlLab · 小车与倒立摆

先用鼠标拖动小车，试着接住快倒下的杆。再用 Python 一步步实现自动调速、定点停车，最后让小车自己把杆稳住。

ControlLab 是面向初学者的 Windows 教学软件。前 3 关体验平衡、运动与推力，第 4～7 关学习速度 PID、串级控制、倒立摆双 PD 和 LQR。点击顶部关卡名即可自由选课。

## 下载与更新

**0.12.4 正式版 · Windows x64**　[下载安装包](https://github.com/Herd1s/Control_study/releases/download/unity-v0.12.4/ControlLab-Unity-Setup-0.12.4.exe) · [下载便携版](https://github.com/Herd1s/Control_study/releases/download/unity-v0.12.4/ControlLab-Unity-Portable-0.12.4-windows-x64.zip) · [版本说明](https://github.com/Herd1s/Control_study/releases/tag/unity-v0.12.4)

- **首次使用**　安装时默认勾选「创建桌面快捷方式」和「安装完成后启动软件」，可分别取消。无需另装 Unity、Python 或 Node.js。若电脑缺少 WebView2，安装器会联网补齐。
- **便携版**　完整解压后运行，需已安装 WebView2。直接解压不会创建桌面快捷方式。
- **已安装旧版**　从 0.2.0 起，可在「设置 → 软件更新」中依次点击「检查更新」「下载更新」「安装并重新打开」。升级会保留学习进度和小车装扮。

[第 8 关「强化学习」](unity-prototype/Documentation/chapter8-preview.png)已预留入口，训练功能尚未开放。

<details>
<summary>查看实验录像、Python 练习和调参曲线</summary>

第 6、7 关的杆倒下后会继续摆动。试试把推力设为零，观察[完整的 10 秒角度曲线](unity-prototype/Documentation/balance-swing-zero.png)。

第 4～7 关从各自的第一节开始，再逐步写代码。试着把[位置和速度两环串起来](unity-prototype/Documentation/chapter5-inner.png)，再用[两组 PD 接住杆并回中](unity-prototype/Documentation/chapter6-sum.png)。到第 7 关，看看[对稳杆和用力的不同偏好](unity-prototype/Documentation/chapter7-weights.png)怎样影响 LQR。

[第三关回中实录](unity-prototype/Documentation/spring-slider.mp4) · [第四关读写](unity-prototype/Documentation/speed-entry-intro.png) · [固定推力](unity-prototype/Documentation/speed-entry-constant.png) · [比例反馈](unity-prototype/Documentation/speed-entry-p.png)

想试试调参，先在第四关「我的代码」中选「对比」里的纯 P 试跑，把增益从 4 换成 30。第四关的 Python 推力不再限幅。看一看速度振荡时，车会不会掉头。第五关比对位置和速度，第六关看看减小阻尼后杆还能站多久。试跑会保留自己的 Python 草稿。[查看实测曲线和解释](unity-prototype/Documentation/GAIN_ANALYSIS.md)

</details>

![第一关完成后，可以继续练习或进入下一关](unity-prototype/Documentation/journey-clear.png)

## 从哪里开始

[先看一遍过关动画](unity-prototype/Documentation/first-to-second.mp4)

首次打开软件，给小车取个名字，选颜色、贴照片或涂鸦。点击「完成」，小车会从左侧驶到中央，进入第一关。

**第一次拖动车身，让小车实际移动至少 4 厘米，再松手。** 哪怕杆倒了，也算完成第一关。短暂提示后，第二关从车静止、杆竖直的状态开始。想留在第一关，点「继续练习」或再抓住小车即可。以后回来练习时不会自动跳转。

第 2～6 关达成目标后，「下一关」会亮起，等你自己点击再换课。想先看后面的内容，也可以随时点「下一关」。第 7 关可回顾课程。[查看第二关](unity-prototype/Documentation/journey-second.png) · [查看自由选课菜单](unity-prototype/Documentation/chapter8-preview.png)

## 从拖动滑块到写第一行推力指令

第三关按住滑块施力，松手回中。第四关从 `return 0.8` 开始。改一下目标，看看车为什么没有跟着调头。每次遇到新问题，先拖动一个系数试算，再用 Python 验证。最后把三项推力合起来，就得到了 PID 公式。

[为什么加积分](unity-prototype/Documentation/speed-why-i.png) · [三项合成推力](unity-prototype/Documentation/speed-pid-sum.png) · [拖动 Kp 对比车速](unity-prototype/Documentation/speed-curve-kp10.png) · [查看练习与公式](unity-prototype/Documentation/COURSE_GUIDE.md)

## 先试一次反向推车

选「3 · 推力与速度」，把滑块拖到约 +0.8 N 并按住，等速度接近 +1 m/s，再松手滑行或把推力调向左边，就能点亮这一关。手动推车和第四关速度 PID 共用同一个电机模型，可以直接比较两种方法。

也可以点「看演示」。小车从静止出发，前 3 秒向右推 +1.6 N，第 3～6 秒改为 −0.8 N，最后 4 秒撤力滑行。10 秒后演示结束，车若还在动，会靠阻力继续减速。只看演示不会点亮关卡。[0.8.0 教学录像](unity-prototype/Documentation/force-in-motion.mp4)可供老师课前预览。

演示中随时拖动滑块就能接手。打开课程菜单会暂停演示，关闭后接着看。点「撤力」或「结束演示」可提前撤掉推力，点「重置」则直接回到静止状态。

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
