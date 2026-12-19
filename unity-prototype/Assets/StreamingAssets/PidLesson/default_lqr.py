# 试试 "balanced"、"angle" 或 "effort"。
preset = "balanced"

def control(target, position, velocity, angle, angular_velocity,
            applied_force, pending_force_0, pending_force_1, dt):
    # 先读四个运动量，再读三个电机状态。
    state = (position - target, velocity, angle, angular_velocity,
             applied_force, pending_force_0, pending_force_1)
    # 每个状态乘对应增益，求和再取负。
    K = GAINS[preset]
    force = -sum(k * z for k, z in zip(K, state))
    return max(-6.0, min(6.0, force))


# 下面是用不同权重预先求好的反馈增益。
GAINS = {
    "balanced": (-1.81746821686, -5.68614117381, -60.65023427513, -15.43969126254, 1.32008988220, 0.21019090356, 0.19151396345),
    "angle": (-1.28501296507, -5.16066426688, -59.87340224747, -15.08699070905, 1.32109586180, 0.21037277884, 0.19170329958),
    "effort": (-0.64895289771, -3.86370828570, -49.69614346078, -12.61622973970, 1.17031853161, 0.18703056088, 0.17180002977),
}
