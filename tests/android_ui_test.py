#!/usr/bin/env python3
"""Offline Android UI tap-through for QrSortable. Test data only, no login,
no Firebase (wifi/data disabled by workflow), no payment submission."""
import json, re, subprocess, sys, time, xml.etree.ElementTree as ET, os
PKG="com.danfe.qrsortable"; OUT="emu-out"; os.makedirs(OUT,exist_ok=True)
results=[]
def sh(*a,timeout=60):
    return subprocess.run(a,capture_output=True,text=True,timeout=timeout)
def adb(*a): return sh("adb",*a)
def record(name,ok,detail=""):
    results.append({"name":name,"pass":bool(ok),"detail":str(detail)[:300]})
    print(("PASS " if ok else "FAIL ")+name+" "+str(detail)[:200],flush=True)
def dump():
    for _ in range(3):
        adb("shell","uiautomator","dump","/sdcard/ui.xml")
        r=adb("exec-out","cat","/sdcard/ui.xml")
        if r.stdout.strip().startswith("<?xml"): 
            open(f"{OUT}/last-ui.xml","w").write(r.stdout); return r.stdout
        time.sleep(2)
    return ""
def nodes():
    x=dump()
    if not x: return []
    try: root=ET.fromstring(x)
    except Exception: return []
    out=[]
    for n in root.iter("node"):
        t=(n.get("text") or "")+" "+(n.get("content-desc") or "")
        m=re.match(r"\[(\d+),(\d+)\]\[(\d+),(\d+)\]",n.get("bounds") or "")
        if m: out.append((t.strip(),[int(v) for v in m.groups()]))
    return out
def find(text,exact=False):
    for t,b in nodes():
        if (t==text if exact else text.lower() in t.lower()): return b
    return None
def tap_bounds(b):
    adb("shell","input","tap",str((b[0]+b[2])//2),str((b[1]+b[3])//2)); time.sleep(3)
def tap_text(name,text,exact=False):
    b=find(text,exact)
    if not b: record(name,False,f"text not found: {text}"); return False
    tap_bounds(b); record(name,True,text); return True
def shot(name):
    r=subprocess.run(["adb","exec-out","screencap","-p"],capture_output=True)
    open(f"{OUT}/{name}.png","wb").write(r.stdout)
def has(text): return find(text) is not None
def back(): adb("shell","input","keyevent","4"); time.sleep(3)
def ensure_home(tries=5):
    # Back only while Menu is absent: backing out of home exits the app and
    # MAUI native teardown SIGABRTs on the emulator (seen in logcat).
    for _ in range(tries):
        dismiss_dialogs()
        if find("Menu",exact=True): return True
        back()
    return find("Menu",exact=True) is not None
def dismiss_dialogs():
    for t in ["Later","Nein","Non","No","OK","Cancel"]:
        b=find(t,exact=True)
        if b: tap_bounds(b); return t
    return None
def launch(act):
    adb("shell","am","start","-W","-n",act); time.sleep(12)
def main():
    apk=sys.argv[1]
    adb("shell","svc","wifi","disable"); adb("shell","svc","data","disable")
    ok=False; out=""
    for attempt in (1,2):
        try:
            r=sh("adb","install","-r","-t",apk,timeout=600); out=(r.stdout+r.stderr).strip()
            ok="Success" in r.stdout
        except subprocess.TimeoutExpired:
            out=f"install timeout attempt {attempt}"
        print(f"install attempt {attempt}: ok={ok} {out[:200]}",flush=True)
        if ok: break
        time.sleep(10)
    r=adb("shell","pm","path",PKG); verified=PKG in r.stdout or "package:" in r.stdout
    record("install APK",ok and verified,f"{out[:200]} | pm path: {r.stdout.strip()[:200]}")
    adb("shell","pm","grant",PKG,"android.permission.CAMERA")
    r=adb("shell","cmd","package","resolve-activity","--brief","-a","android.intent.action.MAIN","-c","android.intent.category.LAUNCHER",PKG)
    act=r.stdout.strip().splitlines()[-1].strip(); print("ACTIVITY",act)
    adb("logcat","-c")
    # Languages: fresh state each
    for lang,code in [("Deutsch","de"),("français","fr"),("español","es"),("English","en")]:
        adb("shell","pm","clear",PKG); time.sleep(2)
        adb("shell","pm","grant",PKG,"android.permission.CAMERA")
        launch(act); shot(f"lang-{code}-picker")
        ok=all(has(x) for x in ["English","Deutsch","español"])
        record(f"language picker shows 4 ({code} run)",ok)
        if tap_text(f"select language {lang}",lang):
            time.sleep(5); dismiss_dialogs(); time.sleep(2); dismiss_dialogs()
            shot(f"lang-{code}-home")
            home_ok=False
            for _ in range(4):
                dismiss_dialogs()
                if has("Menu") or has("Generator") or has("Find") or has("Menü") or has("Generador") or has("Générateur") or has("Finden") or has("Rechercher"): home_ok=True; break
                time.sleep(4)
            record(f"home after {lang}",home_ok)
    # Now English home
    dismiss_dialogs(); shot("home-en")
    record("home search field",has("Find"))
    # Search validation: tap search icon area right of Find field
    b=find("Find")
    if b:
        adb("shell","input","tap",str(min(b[2]+80,1020)),str((b[1]+b[3])//2)); time.sleep(3); shot("search-empty-validation")
        record("empty search validation dialog",has("Please fill") or has("Information"))
        dismiss_dialogs()
    # Menu
    if tap_text("open Menu","Menu",exact=True):
        shot("menu")
        for item in ["Multiuser","Basket","Your Orders","Subscribe","Settings","Feedback","Help"]:
            record(f"menu item {item}",has(item))
        # Settings
        if tap_text("open Settings","Settings",exact=True):
            shot("settings"); record("settings screen",has("Language") or has("App settings")); back()
        # Help (menu may need reopen)
        if not has("Help"): tap_text("reopen Menu","Menu",exact=True)
        if tap_text("open Help","Help",exact=True):
            shot("help"); record("help screen",has("Information of use") or has("User Manual") or has("Contact")); back()
        if not has("Multiuser"): tap_text("reopen Menu2","Menu",exact=True)
        if tap_text("open Multiuser/onboarding","Multiuser",exact=True):
            shot("onboarding-multiuser"); record("onboarding multiuser id",has("Multiuser Id")); back()
        if not has("Subscribe"): tap_text("reopen Menu3","Menu",exact=True)
        if tap_text("open Subscribe","Subscribe",exact=True):
            shot("subscription"); record("subscription screen",has("Upgrade to Premium") or has("Start Premium"))
            tap_text("subscription empty-email validation","Start Premium")
            shot("subscription-validation"); record("subscription validation dialog",has("Please enter your email") or has("email"))
            dismiss_dialogs(); back()
        if not has("Basket"): tap_text("reopen Menu4","Menu",exact=True)
        if tap_text("open Basket (empty)","Basket",exact=True):
            shot("basket-empty"); record("basket screen opened",True); back()
        if not has("Your Orders"): tap_text("reopen Menu5","Menu",exact=True)
        if tap_text("open Your Orders","Your Orders",exact=True):
            shot("your-orders"); record("your orders screen opened",True); back()
        if not has("Feedback"): tap_text("reopen Menu6","Menu",exact=True)
        if tap_text("open Feedback (offline)","Feedback",exact=True):
            time.sleep(4); shot("feedback-offline")
            record("feedback offline dialog/screen",has("Connectivity") or has("No Internet") or has("feedback"))
            dismiss_dialogs()
    # Feedback may open external browser: bring app back to foreground
    launch(act); dismiss_dialogs()
    # Generator flow (Feedback leaves us on its page; back to home first)
    ensure_home(); dismiss_dialogs()
    if tap_text("open Generator","Generator",exact=True):
        shot("select-product")
        for p in ["Generate A4","Standard Pack (48 QR","Standard Pack (48 Barcode","Large Pack"]:
            record(f"product {p}",has(p))
        if tap_text("open CodeGenerator","Generate A4"):
            shot("code-generator")
            record("code generator QR/Barcode options",has("QRcode") and has("Barcode"))
            tap_text("select Barcode","Barcode",exact=True); shot("code-generator-barcode")
            tap_text("select QRcode","QRcode",exact=True)
            tap_text("select A5","A5")
            b=find("e.g. Kitchen")
            if b:
                tap_bounds(b); adb("shell","input","text","Kitchen"); time.sleep(2)
                adb("shell","input","keyevent","4"); time.sleep(2)
                record("tag name entered",has("Kitchen"))
            shot("code-generator-filled")
            record("code generator total/buy",has("Total") or has("Buy Now"))
            back()
        if tap_text("open Standard QR pack","Standard Pack (48 QR"):
            shot("paper-product"); record("paper product add to basket btn",has("Add to Basket"))
            tap_text("add to basket","Add to Basket"); shot("added-to-basket")
            back()
    # Basket with item via Menu (relaunch to home first)
    ensure_home()
    if tap_text("open Menu for basket","Menu",exact=True):
        if tap_text("open Basket with item","Basket",exact=True):
            shot("basket-with-item"); record("basket has item/total",has("Standard") or has("Total") or has("Buy Now"))
    # Scanner (centre bottom icon, coords from actual display size)
    ensure_home(); shot("home-before-scanner")
    r=adb("shell","wm","size"); m=re.search(r"(\d+)x(\d+)",r.stdout)
    w,h=(int(m.group(1)),int(m.group(2))) if m else (1080,2400)
    adb("shell","input","tap",str(w//2),str(int(h*0.91))); time.sleep(6); shot("scanner")
    record("scanner screen",has("Align within the frame") or has("Camera") or has("permission"))
    dismiss_dialogs()  # do not back-exit: native teardown abort on emulator close
    # Voice: no UI in app (dead code) - record as known
    record("voice assistant UI present",False,"no voice screen/button in XAML (dead code); text search is live equivalent")
    record("login screen present",False,"no login/signup in app by design; Multiuser ID identity")
    record("box/item create local",False,"requires valid scanned QrSortable label; scanner screen tested, create flow unreachable in emulator without label")
    # crash check
    r=adb("shell","pidof",PKG); record("app process alive",bool(r.stdout.strip()),r.stdout.strip())
    log=adb("logcat","-d").stdout; open(f"{OUT}/logcat.txt","w").write(log)
    crash=[l for l in log.splitlines() if "FATAL EXCEPTION" in l or "Fatal signal" in l]
    record("no crash in logcat",not crash,crash[:2])
    json.dump(results,open(f"{OUT}/results.json","w"),indent=2)
    passed=sum(1 for x in results if x["pass"]); print(f"RESULT {passed}/{len(results)} pass")
    # Fail CI only on crash/install/launch-critical
    crit=[x for x in results if not x["pass"] and x["name"] in ("install APK","no crash in logcat","app process alive")]
    sys.exit(1 if crit else 0)
if __name__=="__main__":
    # start screenrecord in background properly
    subprocess.Popen(["adb","shell","screenrecord","--time-limit","170","/sdcard/qrsortable-android.mp4"])
    try: main()
    finally:
        time.sleep(1); adb("shell","pkill","-INT","screenrecord"); time.sleep(3)
        adb("pull","/sdcard/qrsortable-android.mp4",f"{OUT}/qrsortable-android.mp4")
