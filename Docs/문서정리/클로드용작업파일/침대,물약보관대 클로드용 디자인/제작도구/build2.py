import base64, io, json
from PIL import Image
A = r"C:/Users/ASUS/Desktop/UnityProject/GitHub/BehindTheGear/BehindTheGear/Assets/"
def uri(path=None, im=None, fmt="PNG"):
    if im is None: data = open(path, 'rb').read()
    else:
        b = io.BytesIO(); im.save(b, fmt, **({"quality": 86} if fmt == "JPEG" else {"optimize": True})); data = b.getvalue()
    return "data:image/%s;base64," % fmt.lower() + base64.b64encode(data).decode()
def cropped(path):
    im = Image.open(path).convert("RGBA"); return uri(im=im.crop(im.getbbox()))
frame = uri(A + "!UI/Other/Button_9-Slice.png"); btn = uri(A + "!UI/Main/Main_Button.png")
gear = uri(A + "!UI/Inventory/Assets/Gear.png"); plus = uri(A + "!UI/Inventory/Assets/Plus.png")
face = uri(im=Image.open(A + "!Pictures/셀레나_두상.png").convert("RGB").resize((180, 180), Image.LANCZOS), fmt="JPEG")

PAGES = {
 "bed": dict(
    title="침대 씬 시안", h1="침대 씬 시안 3종", icon=cropped(A + "!UI/Base/Icons/Bed.png"), name="침대", infoline="마지막 저장<br>기록 없음",
    lead="지금 침대 씬과 같은 정면 구도의 방에, 디자이너 그림의 색과 도트 기법을 입힌 시안입니다. 위의 화면 비율 버튼으로 방·셀레나·저장 패널이 차지하는 비율을 바꿔 볼 수 있습니다. 저장하기를 누르면 저장 뒤 모습으로 바뀝니다.",
    upg="침대 강화 Lv.1 → Lv.2<small>최대 HP +10 → +20</small>",
    txt=dict(btn="지금 저장하기", btnDone="저장 완료", st="저장할 수 있습니다", stDone="방금 저장했습니다", toast="일지에 기록했습니다",
             say="오늘 일은 적어 두고 푹 쉬세요.", sayDone="기록해 뒀어요. 잘 자요, 이든 씨."),
    states=("0", "1"),
    cands=[("a", "시안 A", "원본 침대 방 그대로", "기지 침대 방의 소품을 정면에서 본 모습입니다. 철제 침대, 구리 스탠드 등불, 서랍장, 바닥의 일지.",
            [("저장 뒤", "일지를 덮고 등불이 꺼짐"), ("장점", "기지 화면의 침대 방과 바로 이어짐"), ("주의", "셋 중 가장 단조로움")]),
           ("b", "시안 B", "일지 쓰는 책상", "침대 옆 나무 책상에 일지와 작은 등불. 벽에는 메모, 판자로 막은 창.",
            [("저장 뒤", "책상의 일지를 덮고 등불이 꺼짐"), ("장점", "저장이 '일지에 기록한다'로 읽힘"), ("주의", "새로 그릴 소품이 가장 많음")]),
           ("c", "시안 C", "난로 곁 잠자리", "구리 연통이 달린 난로 옆 침대, 나무 상자 협탁 위의 일지. 벽 한쪽은 벽돌이 드러남.",
            [("저장 뒤", "일지를 덮고 난로 불이 잦아듦"), ("장점", "가장 따뜻함. 체력을 회복하는 곳 느낌"), ("주의", "대장간 방의 난로와 겹쳐 보일 수 있음")])]),
 "pot": dict(
    title="물약 보관대 씬 시안", h1="물약 보관대 씬 시안 3종", icon=cropped(A + "!UI/Other/HP_Example_Potion.png"), name="물약 보관대", infoline="체력 물약 ×2",
    lead="침대 씬과 같은 정면 구도의 방에, 디자이너 그림의 색과 도트 기법을 입힌 시안입니다. 위의 화면 비율 버튼으로 방·셀레나·수령 패널이 차지하는 비율을 바꿔 볼 수 있습니다. 물약 수령을 누르면 꽂혀 있던 물약이 사라집니다.",
    upg="보관대 강화 Lv.1 → Lv.2<small>대기 900초 → 870초</small>",
    txt=dict(btn="물약 수령", btnDone="수령 완료", st="수령할 수 있습니다", stDone="다시 채우는 중 15:00", toast="체력 물약 ×2 수령",
             say="두 병 꽂아 뒀어요. 무리하지 마세요.", sayDone="다시 채워 둘게요. 조금만 기다려요."),
    states=("0", "1"),
    cands=[("a", "시안 A", "철제 보관 카트", "기지 물약 아이콘의 회색 카트가 방 가운데에 있고, 뒤에는 흰 선반과 나무 상자.",
            [("장점", "기지 아이콘과 바로 이어짐. 물약이 가장 눈에 띔"), ("주의", "창고 같은 인상")]),
           ("b", "시안 B", "셀레나의 작업대", "대장간 방의 나무 작업대 위에 시험관 꽂이와 약병, 옆에는 난로, 벽에는 메모.",
            [("장점", "셀레나가 여기서 약을 만든다는 게 보임"), ("주의", "새로 그릴 소품이 가장 많음")]),
           ("c", "시안 C", "흰 벽 선반", "지금 기지 물약 방의 흰 선반을 크게 키우고 가운데 칸에 물약을 꽂음.",
            [("장점", "기지 화면의 물약 방과 가장 비슷함"), ("주의", "물약이 다른 병들 사이에 섞여 덜 눈에 띔")])]),
}
tpl = open("template2.html", encoding="utf-8").read()
for key, pg in PAGES.items():
    S = {k: [uri(f"out/f_{key}_{k}{i}.png") for i in (0, 1)] for k in "abc"}
    sec = ""
    for k, tag, name, desc, rows in pg["cands"]:
        dl = "".join("<dt>%s</dt><dd>%s</dd>" % r for r in rows)
        sec += """
  <section class="concept" data-k="%(k)s">
    <div class="stage l1">
      <img class="scene" alt="%(name)s 시안" src="%(src)s">
      <div class="colbg"></div>
      <div class="ui back">← 기지로 돌아가기</div>
      <div class="ui toast"></div>
      <div class="ui box panel">
        <div class="ttl">%(fac)s</div>
        <div class="info"><img alt="" src="%(icon)s"><span>%(infoline)s</span></div>
        <div class="st"></div>
        <button class="btn" id="btn-%(k)s" type="button"></button>
        <div class="upg"><img class="gear" alt="" src="%(gear)s"><span>%(upg)s</span><img class="plus" alt="강화" src="%(plus)s"></div>
      </div>
      <div class="ui box sel"><img alt="셀레나" src="%(face)s"><div class="say"><b>셀레나</b><span></span></div></div>
    </div>
    <div class="side">
      <div class="tag">%(tag)s</div>
      <h2>%(name)s</h2>
      <p>%(desc)s</p>
      <dl>%(dl)s</dl>
      <button class="reset" id="reset-%(k)s" type="button">처음 상태로</button>
    </div>
  </section>""" % dict(k=k, name=name, src=S[k][0], fac=pg["name"], icon=pg["icon"], infoline=pg["infoline"], gear=gear, upg=pg["upg"], plus=plus, face=face, tag=tag, desc=desc, dl=dl)
    html = tpl
    for a, b in dict(TITLE=pg["title"], H1=pg["h1"], LEAD=pg["lead"], FRAME=frame, BTN=btn, SECTIONS=sec,
                     IMG=json.dumps(S), TXT=json.dumps(pg["txt"], ensure_ascii=False)).items():
        html = html.replace("@@" + a + "@@", b)
    assert "@@" not in html
    fn = "bed-room-concepts.html" if key == "bed" else "potion-room-concepts.html"
    open(fn, "w", encoding="utf-8").write(html); print(fn, len(html))
