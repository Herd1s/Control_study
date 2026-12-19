# angle 使用弧度；向右倾斜为正。返回小车期望推力（N）。
# 角度环先接住杆，位置环再让小车慢慢回到 target。
kp_angle = 34.0
kd_angle = 15.0
kp_position = 3.3
kd_position = 7.0


def control(target, position, velocity, angle, angular_velocity, dt):
    force = (kp_angle * angle + kd_angle * angular_velocity
             + kp_position * (position - target) + kd_position * velocity)
    return max(-6.0, min(6.0, force))
