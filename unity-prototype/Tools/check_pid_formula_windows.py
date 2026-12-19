"""Windows smoke test for the speed PID plot and the separate balance lesson."""
from pathlib import Path
from datetime import datetime, timezone
from ctypes import wintypes
import ctypes, json, sys, time
import subprocess
from check_chapter_four_windows import PidSession
from check_pid_immediate_exit_windows import healthy_close
from check_studio_windows import user32

root=Path(__file__).resolve().parents[1]
out=root/'Logs/Verification'/('pid-formula-'+datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S%fZ'))
profile=out/'profile'
profile.mkdir(parents=True)
player=Path(sys.argv[1]).resolve()
result={'passed':False}
point=wintypes.POINT()
user32.GetCursorPos(ctypes.byref(point))
s=None
def visible(a,name):
    return ((a.get('pidWebUi') or {}).get('rects') or {}).get(name,{}).get('visible',False)
def screenshot(s):
    a=s.current()
    rect=a['pidEditorBounds']
    p=wintypes.POINT(0,0)
    user32.ClientToScreen(s.hwnd,ctypes.byref(p))
    left,top=int(p.x+rect['x']),int(p.y+rect['y'])
    exe=ctypes.create_unicode_buffer(260)
    ctypes.windll.kernel32.GetWindowsDirectoryW(exe,len(exe))
    ps=str(Path(exe.value)/'System32/WindowsPowerShell/v1.0/powershell.exe')
    w,h=int(rect['width']),int(rect['height'])
    dest=str(out/'pid-formula-guide.png').replace("'","''")
    code=f"""Add-Type -AssemblyName System.Drawing
$b=New-Object System.Drawing.Bitmap({w},{h})
$g=[Drawing.Graphics]::FromImage($b)
$g.CopyFromScreen({left},{top},0,0,$b.Size)
$b.Save('{dest}',[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$b.Dispose()
"""
    subprocess.run([ps,'-NoProfile','-NonInteractive','-Command',code],check=True,creationflags=0x08000000)
try:
    s=PidSession(player,out,profile,1152,720,'pid-formula')
    s.start();s.click('studio-finish')
    s.wait(lambda a:a['flowStage']=='Lesson','expected lesson',timeout=12)
    s.click('chapter-picker');s.wait(lambda a:a['courseMenuOpen'],'expected menu')
    s.click('chapter-four')
    s.open_main_code(4, first_visit=True)
    s.web_click('formula')
    s.wait(lambda a:a['pidWebUi']['exercise']=='formula' and visible(a,'next'),'formula page missing')
    s.web_click('next')
    a=s.wait(lambda a:visible(a,'formulaDone'),'plot did not open',timeout=55)
    assert a['stepIndex']==0 and not a['isRunning']
    time.sleep(.85)
    screenshot(s)
    s.web_click('formulaStep')
    s.web_click('formulaPlay')
    time.sleep(.45)
    s.web_click('formulaPlay')
    s.web_click('formulaDone')
    s.wait(lambda a:not visible(a,'formulaDone') and visible(a,'next'),'guide did not close',timeout=55)
    s.web_click('next')
    s.wait(lambda a:visible(a,'formulaDone'),'guide did not reopen')
    s.web_click('formulaDone')
    s.wait(lambda a:not visible(a,'formulaDone'),'guide is still open')
    s.click('chapter-picker')
    s.wait(lambda a:a['courseMenuOpen'],'expected menu')
    s.click('chapter-six')
    a=s.open_main_code(6, first_visit=True)
    assert not visible(a,'formulaDone') and not visible(a,'formula')
    s.web_click('run')
    a=s.wait(lambda a:a['stepIndex']>=10,'existing controller did not advance',timeout=40)
    assert not a['pidError']
    assert a['pidCode'].startswith('# ')
    s.web_click('stop')
    result.update(passed=True,step=a['stepIndex'],guideReopened=True,course=a['chapter'])
except Exception as e:
    result['error']=str(e)
finally:
    if s:
        close=s.close();result['session']=close
        result['passed']=result['passed'] and healthy_close(close)
    user32.SetCursorPos(point.x,point.y)
    (out/'result.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({'folder':str(out),'passed':result['passed'],'error':result.get('error')},ensure_ascii=False))
sys.exit(0 if result['passed'] else 1)
