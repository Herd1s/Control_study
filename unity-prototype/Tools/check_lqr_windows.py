"""Windows Player smoke test using an isolated profile and normal UI."""
import sys, json, time
from pathlib import Path
from datetime import datetime, timezone
import ctypes
from ctypes import wintypes
from check_chapter_four_windows import PidSession, web_ready
from check_pid_immediate_exit_windows import healthy_close
from check_studio_windows import user32

root=Path(__file__).resolve().parents[1]
player=Path(sys.argv[1]).resolve()
out=root/'Logs/Verification'/('lqr-player-'+datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S%fZ'))
profile=out/'profile'
profile.mkdir(parents=True)
report={'player':str(player),'passed':False}
point=wintypes.POINT()
user32.GetCursorPos(ctypes.byref(point))
s=None
try:
    s=PidSession(player,out,profile,1152,720,'lesson-7')
    s.start()
    s.click('studio-finish')
    s.wait(lambda a:a['flowStage']=='Lesson','expected lesson',timeout=12)
    s.click('chapter-picker')
    s.wait(lambda a:a['courseMenuOpen'],'menu not open',timeout=5)
    s.click('chapter-seven')
    state=s.open_main_code(7, first_visit=True)
    assert 'GAINS' in state['pidCode'] and state['stepIndex']==0 and not state['isRunning']
    s.web_click('compare')
    time.sleep(.3)
    s.key(0x09)
    s.key(0x0d)
    trial=s.wait(lambda a:a['stepIndex']>10,'baseline comparison did not start',timeout=35)
    assert trial['pidCode']==state['pidCode']
    s.web_click('stop')
    s.wait(lambda a:not a['isRunning'] and web_ready(a),'trial did not stop',timeout=10)
    s.web_click('run')
    s.wait(lambda a:a['stepIndex']>5,'LQR did not step',timeout=35)
    state=s.wait(lambda a:a['balanceTruncated'] and not a['isRunning'],'LQR did not finish ten sim seconds',timeout=100)
    assert not state['pidError'] and not state['balanceTerminated'] and state['stepIndex']==500
    assert abs(state['x'])<.05 and abs(state['theta'])<.018
    s.capture('chapter-seven-finished.png')
    report.update(passed=True, steps=state['stepIndex'], finalPosition=state['x'], finalAngle=state['theta'])
except Exception as exc:
    report['error']=str(exc)
finally:
    if s:
        result=s.close()
        report['session']=result
        report['passed'] = report['passed'] and healthy_close(result)
    user32.SetCursorPos(point.x,point.y)
    (out/'result.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({'report':str(out/'result.json'),'passed':report['passed'],'error':report.get('error')},ensure_ascii=False))
sys.exit(0 if report['passed'] else 1)
