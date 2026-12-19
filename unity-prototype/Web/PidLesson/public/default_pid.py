# 本关的推力不限幅。改好参数后点「运行」。
kp = 4.0
ki = 2.0
kd = 0.1

integral = 0.0
previous_actual = None


def control(target, actual, dt):
    global integral, previous_actual

    error = target - actual
    integral += error * dt
    derivative = (0.0 if previous_actual is None
                  else -(actual - previous_actual) / dt)

    previous_actual = actual
    # P 看现在的误差，I 累积误差，D 缓和速度变化。
    return kp * error + ki * integral + kd * derivative
