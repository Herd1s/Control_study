"""Independent sampled plant and local, unsaturated closed-loop analysis."""
import math

import numpy as np


class Dynamics:
    def __init__(self, dt, mass, drag, tau, delay, positionMaxForce):
        self.dt, self.delay, self.position_limit = dt, delay, positionMaxForce
        if delay < 1:
            raise ValueError("Expected a delayed motor")
        # Augment [x, v, force] with the command held constant over this step.
        # The matrix exponential below is independent of the C# closed form.
        generator = dt * np.array([
            [0, 1, 0, 0],
            [0, -drag / mass, 1 / mass, 0],
            [0, 0, -1 / tau, 1 / tau],
            [0, 0, 0, 0],
        ])
        term = np.eye(4)
        transition = term.copy()
        for k in range(1, 65):
            term = term @ generator / k
            transition += term
            if np.abs(term).max() < 1e-17:
                break
        else:
            raise ArithmeticError("Motor transition series did not converge")
        self.plant = transition[:3]

    def largest_pole(self, kp, ki, kd, kp_position=0):
        # Local deviations from equilibrium. The speed loop has no position
        # feedback, so omit the unobservable free position integrator.
        def update(state):
            velocity, force, *queue = state
            integral = queue.pop() if ki else 0
            previous = queue.pop() if kd else 0
            x = queue.pop() if kp_position else 0
            error = -velocity - kp_position * x
            integral += self.dt * error
            command = kp * error + ki * integral - kd * (velocity - previous) / self.dt
            xn, vn, fn = self.plant @ (x, velocity, force, queue.pop(0))
            result = [vn, fn, *queue, command]
            if kp_position:
                result.append(xn)
            if kd:
                result.append(velocity)
            if ki:
                result.append(integral)
            return result

        size = 2 + self.delay + bool(kp_position) + bool(ki) + bool(kd)
        matrix = np.column_stack([update(basis) for basis in np.eye(size)])
        return max(np.linalg.eigvals(matrix), key=abs)

    def critical(self, pole, low=4, high=40):
        if not abs(pole(low)) < 1 < abs(pole(high)):
            raise ValueError("Critical gain lies outside the expected bracket")
        for _ in range(48):
            mid = (low + high) / 2
            if abs(pole(mid)) < 1:
                low = mid
            else:
                high = mid
        z = pole(high)
        return dict(gain=high, pole=[float(z.real), float(z.imag)],
                    linearHz=abs(float(np.angle(z))) / (2 * math.pi * self.dt))

    def thresholds(self):
        pole = self.largest_pole
        return {
            "speedPureP": self.critical(lambda k: pole(k, 0, 0)),
            "speedPID": self.critical(lambda k: pole(k, 2, .1)),
            "positionInnerKp_outer1": self.critical(lambda k: pole(k, 2, .1, 1)),
            "positionOuterKp_inner4": self.critical(lambda k: pole(4, 2, .1, k), 1, 10),
            "positionOuterKp_inner10": self.critical(lambda k: pole(10, 2, .1, k), 1, 10),
        }
