# 位置环先决定速度，速度 PID 再决定推力。
kp_position = 1.0
kp = 4.0
ki = 2.0
kd = 0.1

integral = 0.0
previous_velocity = None


def control(target, position, velocity, dt):
    global integral, previous_velocity

    # target、position 的单位是米；目标速度限制在 ±1 m/s。
    desired_velocity = max(-1.0, min(1.0, kp_position * (target - position)))
    error = desired_velocity - velocity
    candidate = integral + error * dt
    derivative = (0.0 if previous_velocity is None
                  else -(velocity - previous_velocity) / dt)

    output = kp * error + ki * candidate + kd * derivative
    if abs(output) <= 6.0 or output * error < 0:
        integral = candidate

    previous_velocity = velocity
    force = kp * error + ki * integral + kd * derivative
    return max(-6.0, min(6.0, force))
