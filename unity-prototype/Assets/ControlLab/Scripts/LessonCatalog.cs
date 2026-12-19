using System;

namespace ControlLab.UnityPrototype
{
    /// <summary>Stable lesson identifiers shared by navigation, saves and editor contexts.</summary>
    public static class LessonCatalog
    {
        public const int Count = 7;
        public static readonly string[] Titles = { "感受平衡", "认识运动", "推力与速度", "速度 PID",
            "控制位置", "让杆站稳", "LQR 状态反馈" };
        public static readonly string[] Hints = { "用手接住快倒下的杆。", "看位置、速度和角度怎样变。",
            "推一推，撤力后还会走多远？", "让代码决定每次推多大力。", "先定车速，再调推力。",
            "既要接住杆，也要让车回中。", "怎样兼顾稳杆、回中和用力？" };
        public static string Title(int lesson) { Validate(lesson); return Titles[lesson - 1]; }
        public static string Caption(int lesson) => lesson + " · " + Title(lesson);
        public static bool HasCode(int lesson) => lesson >= 4 && lesson <= Count;
        // Trial keys are a closed set. Only replace whole assignments in the bundled examples.
        public static string TrialCode(int lesson, string key, string example)
        {
            string gain = key == "p4" ? "4.0" : key == "p10" ? "10.0" : key == "p30" ? "30.0" : null;
            if (lesson == 4 && gain != null)
                return Assign(Assign(Assign(example, "kp", gain), "ki", "0.0"), "kd", "0.0");
            if (lesson == 5 && (gain != null || key == "outer10"))
                return Assign(Assign(example, "kp_position", key == "outer10" ? "10.0" : "1.0"), "kp", gain ?? "10.0");
            if (lesson == 6 && (key == "normal" || key == "weak"))
                return Assign(example, "kd_angle", key == "normal" ? "15.0" : "5.0");
            if (lesson == 7 && (key == "balanced" || key == "angle" || key == "effort"))
                return Assign(example, "preset", "\"" + key + "\"");
            if (lesson == 7 && key == "baseline")
                return "def control(target, position, velocity, angle, angular_velocity, applied_force, pending_force_0, pending_force_1, dt):\n    return 3.3 * (position - target) + 7 * velocity + 34 * angle + 15 * angular_velocity\n";
            return null;
        }

        static string Assign(string code, string name, string value)
        {
            string[] lines = code.Split('\n');
            string prefix = name + " = ";
            int index = Array.FindIndex(lines, line => line.StartsWith(prefix, StringComparison.Ordinal));
            if (index < 0) throw new InvalidOperationException("对比示例中缺少参数 " + name);
            lines[index] = prefix + value;
            return string.Join("\n", lines);
        }
        public static string Example(int lesson)
        {
            if (lesson == 4) return "default_pid.py";
            if (lesson == 5) return "default_position.py";
            if (lesson == 6) return "default_balance.py";
            if (lesson == 7) return "default_lqr.py";
            throw new ArgumentOutOfRangeException(nameof(lesson));
        }
        public static void Validate(int lesson)
        { if (lesson < 1 || lesson > Count) throw new ArgumentOutOfRangeException(nameof(lesson)); }
    }
}
