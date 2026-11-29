import base64, io
from PIL import Image
A = r"C:/Users/ASUS/Desktop/UnityProject/GitHub/BehindTheGear/BehindTheGear/Assets/"

def uri(path=None, im=None, fmt="PNG"):
    if im is None:
        data = open(path, "rb").read()
    else:
        b = io.BytesIO()
        if fmt == "JPEG": im.save(b, fmt, quality=86)
        else: im.save(b, fmt)
        data = b.getvalue()
    return "data:image/%s;base64," % fmt.lower() + base64.b64encode(data).decode()

def crop_uri(path):
    im = Image.open(path).convert("RGBA")
    return uri(im=im.crop(im.getbbox()))

face = uri(im=Image.open(A + "!Pictures/셀레나_두상.png").convert("RGB").resize((200, 200), Image.LANCZOS), fmt="JPEG")
gear = uri(A + "!UI/Inventory/Assets/Gear.png")
bedicon = crop_uri(A + "!UI/Base/Icons/Bed.png")
poticon = crop_uri(A + "!UI/Base/Icons/Potion.png")
hppot = crop_uri(A + "!UI/Other/HP_Example_Potion.png")

HEART = '<svg class="ic" viewBox="0 0 9 8" shape-rendering="crispEdges" aria-hidden="true"><path fill="#c8574a" d="M1 0h2v1h1v1h1V1h1V0h2v1h1v3H8v1H7v1H6v1H5v1H4V7H3V6H2V5H1V4H0V1h1z"/></svg>'
CLOCK = '<svg class="ic" viewBox="0 0 16 16" aria-hidden="true"><circle cx="8" cy="8" r="6.5" fill="none" stroke="currentColor" stroke-width="2"/><path d="M8 4v4.5h3.5" fill="none" stroke="currentColor" stroke-width="2"/></svg>'
COIN = '<svg viewBox="0 0 16 16" role="img" aria-label="코인"><circle cx="8" cy="8" r="7" fill="#d4a652"/><circle cx="8" cy="8" r="4.5" fill="none" stroke="#8a6c34" stroke-width="1.5"/><rect x="7.2" y="5" width="1.6" height="6" fill="#8a6c34"/></svg>'
APIC = '<svg viewBox="0 0 16 16" role="img" aria-label="AP"><path fill="#7fb3e6" d="M9.5 1 3 9h4l-1.5 6L13 6.5H8.5z"/></svg>'

def header(icon, name):
    return (
        '      <img class="a px" alt="" src="%s" style="--x:20;--y:14;--w:54;--h:54;object-fit:contain">\n' % icon +
        '      <div class="a mid" style="--x:88;--y:14;--w:290;--h:54;--f:32">%s</div>\n' % name +
        '      <div class="a mid ctr badge" style="--x:392;--y:24;--w:80;--h:34;--f:20">Lv.1</div>\n'
        '      <div class="a rule" style="--x:20;--y:78;--w:452;--h:2"></div>\n')

def upgrade(y, icon, a, b):
    # Upgrade block: level gear, one "now > next" line, three cost tiles with icons, one wide button.
    return (
        '      <div class="a sec" style="--x:20;--y:%d;--w:452;--h:254">\n' % y +
        '        <img class="a px" alt="" src="%s" style="--x:16;--y:16;--w:72;--h:68">\n' % gear +
        '        <div class="a mid ctr lvn" style="--x:16;--y:16;--w:72;--h:68;--f:28">1</div>\n'
        '        <div class="a row" style="--x:108;--y:16;--w:330;--h:68;--f:30">%s<span>%s</span><span class="sub">▶</span><span class="next">%s</span></div>\n' % (icon, a, b) +
        '        <div class="a mid ctr tile" style="--x:16;--y:100;--w:132;--h:74;--f:24">%s<span>0/10</span></div>\n' % COIN +
        '        <div class="a mid ctr tile" style="--x:160;--y:100;--w:132;--h:74;--f:24">%s<span>0/1</span></div>\n' % APIC +
        '        <div class="a mid ctr tile" style="--x:304;--y:100;--w:132;--h:74;--f:24"><img class="px" alt="기지 부품" src="%s"><span>0/2</span></div>\n' % gear +
        '        <div class="a mid ctr ghost" style="--x:16;--y:190;--w:56;--h:48;--f:28">−</div>\n'
        '        <div class="a mid ctr act" style="--x:84;--y:190;--w:352;--h:48;cursor:default">강화</div>\n'
        '      </div>\n')

bed_panel = header(bedicon, "침대") + (
    '      <div class="a sec" style="--x:20;--y:92;--w:452;--h:170">\n'
    '        <button class="a mid ctr act" id="act" type="button" style="--x:16;--y:16;--w:420;--h:88;--f:32" data-done="저장 완료">저장하기</button>\n'
    '        <div class="a row ctr sub" style="--x:16;--y:116;--w:420;--h:40;--f:22">' + CLOCK + '<span data-done="방금 전">기록 없음</span></div>\n'
    '      </div>\n') + upgrade(276, HEART, "+10", "+20")

pot_panel = header(poticon, "물약 보관대") + (
    '      <div class="a sec" style="--x:20;--y:92;--w:452;--h:190">\n'
    '        <div class="a mid ctr slot" style="--x:16;--y:16;--w:84;--h:84"><img alt="체력 물약" src="' + hppot + '"></div>\n'
    '        <div class="a mid ctr slot" style="--x:110;--y:16;--w:84;--h:84"><img alt="체력 물약" src="' + hppot + '"></div>\n'
    '        <div class="a row" style="--x:214;--y:16;--w:222;--h:54;--f:36">' + CLOCK + '<span data-done="15:00">00:00</span></div>\n'
    '        <div class="a bar" style="--x:214;--y:80;--w:222;--h:14"><i></i></div>\n'
    '        <button class="a mid ctr act" id="act" type="button" style="--x:16;--y:114;--w:420;--h:60;--f:28" data-done="채우는 중">받기</button>\n'
    '      </div>\n') + upgrade(296, CLOCK, "15:00", "14:30")

common = (
    '    <div><h2>화면 구성 원칙</h2><ul>\n'
    '      <li><b>패널</b>: 대사창 바로 위까지 세로 공간을 다 쓰고, 위 칸(주 기능)과 아래 칸(강화)으로 나눔</li>\n'
    '      <li><b>글자 줄이기</b>: 시설 이름, 버튼, 숫자만 남기고 설명 문구는 아이콘으로 바꿈 (하트 = 최대 체력, 시계 = 시간, 동전·번개·톱니 = 코인·AP·기지 부품)</li>\n'
    '      <li><b>대사창</b>: 치료 부스와 같은 위치·크기·모양 그대로</li>\n'
    '      <li>대사는 자리 확인용 예시 문장</li>\n'
    '    </ul></div>\n')

PAGES = {
    "bed": dict(file="bed-room-concepts.html", title="침대 씬 시안", h1="침대 씬 시안 (B · 비율 1)", alt="침대 방 시안",
        lead="패널을 대사창 바로 위까지 넓게 쓰고, 글자를 줄여 아이콘과 숫자 위주로 다시 짠 화면입니다. 저장하기를 누르면 저장 뒤 모습으로 바뀝니다.",
        ph=546, disable="false", toast="일지에 기록했습니다", hint="저장하면 책상의 일지가 덮이고 등불이 꺼집니다.",
        say="오늘 일은 적어 두고 푹 쉬세요.", saydone="기록해 뒀어요. 잘 자요, 이든 씨.", panel=bed_panel,
        notes=common +
            '    <div><h2>침대 패널</h2><ul>\n'
            '      <li>위 칸: 큰 저장 버튼, 그 아래 시계 아이콘과 마지막 저장 시각</li>\n'
            '      <li>아래 칸: 하트 +10 ▶ +20, 필요한 재료 3칸, 강화 버튼</li>\n'
            '      <li>"+10"은 말씀하신 수치. 설정값은 열어 보지 않음</li>\n'
            '    </ul></div>\n'),
    "pot": dict(file="potion-room-concepts.html", title="물약 보관대 씬 시안", h1="물약 보관대 씬 시안 (C · 비율 1)", alt="물약 보관대 방 시안",
        lead="패널을 대사창 바로 위까지 넓게 쓰고, 글자를 줄여 아이콘과 숫자 위주로 다시 짠 화면입니다. 받기를 누르면 선반의 물약 두 병과 패널의 물약 칸이 함께 비워집니다.",
        ph=566, disable="true", toast="체력 물약 ×2", hint="받으면 선반의 물약 두 병이 사라집니다.",
        say="두 병 꽂아 뒀어요. 무리하지 마세요.", saydone="다시 채워 둘게요. 조금만 기다려요.", panel=pot_panel,
        notes=common +
            '    <div><h2>물약 보관대 패널</h2><ul>\n'
            '      <li>위 칸: 받을 물약 2칸(받으면 비어 보임), 남은 시간과 막대, 받기 버튼</li>\n'
            '      <li>아래 칸: 시계 15:00 ▶ 14:30, 필요한 재료 3칸, 강화 버튼</li>\n'
            '      <li>수치는 현재 설정값: 물약 2개, 대기 900초, 강화 1단계당 30초 단축</li>\n'
            '    </ul></div>\n'),
}

tpl = open("template3.html", encoding="utf-8").read()
for key, pg in PAGES.items():
    html = tpl
    vals = dict(TITLE=pg["title"], H1=pg["h1"], LEAD=pg["lead"], ALT=pg["alt"],
                IMG0=uri("out/g_%s0.png" % key), IMG1=uri("out/g_%s1.png" % key), PH=str(pg["ph"]), PANEL=pg["panel"],
                FACE=face, SAY=pg["say"], SAYDONE=pg["saydone"], HINT=pg["hint"], NOTES=pg["notes"],
                DISABLE=pg["disable"], TOAST=pg["toast"])
    for a, b in vals.items():
        html = html.replace("@@" + a + "@@", b)
    assert "@@" not in html
    open(pg["file"], "w", encoding="utf-8").write(html)
    print(pg["file"], len(html))
