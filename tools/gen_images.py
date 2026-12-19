"""Korean versions of the classic UI images that carry English text.

Input : the game's own UI images, extracted exactly as the game builds them
        (Verify --ui-exact <ARENA> <routing index> <dir>  ->  <NAME>.rgba + <NAME>.txt).
        These originals are game data: keep them in a local scratch folder, never commit them.
Output: package/assets/textures/<NAME>.png  (the mod swaps them in by image name, see KoreanPatches.LoadPngPrefix).

Each edit:
  erase - inside a box, pixels that look like the text (a colour test) are removed and refilled from the
          surrounding background (random nearest known pixel, which keeps the texture grain);
  draw  - Korean text with a Galmuri pixel font, in the sampled (or given) text colour, with an optional
          shadow offset, anchored left/centre/right on a point.
Run:  py -3 -I -X utf8 tools/gen_images.py <extracted dir> <galmuri dir> <out dir> [--preview preview.png]
"""
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFont

FONT_FILES = {"g7": "Galmuri7.ttf", "g9": "Galmuri9.ttf", "g11": "Galmuri11.ttf", "g11b": "Galmuri11-Bold.ttf",
              "g11c": "Galmuri11-Condensed.ttf", "g14": "Galmuri14.ttf"}
FONT_SIZES = {"g7": 8, "g9": 10, "g11": 12, "g11b": 12, "g11c": 12, "g14": 15}


# ---- colour tests used to find the English text inside a box -----------------------------------------------
def gold(p):      # orange / gold text and its brown shading (the stone and marble behind it are grey / blue)
    r, g, b = p[:3]
    return r > 55 and r - b > 28 and r >= g


def dark(p):      # black or dark-brown text on light stone / parchment
    r, g, b = p[:3]
    return r + g + b < 200


def grey_text(p):  # OUTPROV: grey letters with an olive shadow (the whole image is the text)
    return p[3] > 0


def red(p):       # red province names on the Tamriel map (and their dark-red edge)
    r, g, b = p[:3]
    return r > 90 and r - g > 45 and r - b > 40


def mint(p):      # light green EXIT letters on the green map button
    r, g, b = p[:3]
    return g > 150 and g - r > 50


TESTS = {"gold": gold, "dark": dark, "all": grey_text, "red": red, "mint": mint}


def make_test(name, im, box):
    """'ink' = the darkest ink in the box (map labels and banners use one dark palette colour each)."""
    if name != "ink":
        return TESTS[name]
    px = im.load()
    x0, y0, x1, y1 = box
    lum = [sum(px[x, y][:3]) for y in range(y0, y1) for x in range(x0, x1)]
    limit = min(lum) + 75

    def ink(p):
        return sum(p[:3]) <= limit
    ink.dark = True
    return ink


# ---- edits --------------------------------------------------------------------------------------------------
def erase(im, box, test, grow=1, rng=None):
    """Remove text pixels in box and refill them from nearby background pixels."""
    rng = rng or random.Random(1)
    px = im.load()
    x0, y0, x1, y1 = box
    mask = set()
    for y in range(y0, y1):
        for x in range(x0, x1):
            if test(px[x, y]):
                mask.add((x, y))
    for _ in range(grow):  # anti-aliased edges and the shadow next to each letter
        mask |= {(x + dx, y + dy) for x, y in mask for dx, dy in ((1, 0), (0, 1), (1, 1), (-1, 0), (0, -1))
                 if x0 <= x + dx < x1 and y0 <= y + dy < y1}
    if im.mode == "RGBA" and test is grey_text:
        for x, y in mask:
            px[x, y] = (0, 0, 0, 0)
        return
    todo = set(mask)
    while todo:
        ready = []
        for x, y in todo:
            near = [(x + dx, y + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1)
                    if (dx or dy) and (x + dx, y + dy) not in todo
                    and 0 <= x + dx < im.width and 0 <= y + dy < im.height]
            if near:
                ready.append(((x, y), near))
        if not ready:
            break
        for (x, y), near in ready:
            px[x, y] = px[rng.choice(near)]
            todo.discard((x, y))


def sample_colour(im, box, test):
    px = im.load()
    x0, y0, x1, y1 = box
    hits = [px[x, y][:3] for y in range(y0, y1) for x in range(x0, x1) if test(px[x, y])]
    if test is gold:
        hits = [c for c in hits if c[0] > 110] or hits
    if not hits:
        return (255, 255, 255)
    hits.sort(key=lambda c: sum(c))
    if test is dark or getattr(test, "dark", False):
        return hits[len(hits) // 10]  # dark ink: take a dark member, not the anti-aliased edge
    return hits[len(hits) * 2 // 3]  # a bright-ish member: the letter face, not its shadow


def text_size(font, text):
    l, t, r, b = font.getbbox(text)
    return r - l, b - t, l, t


def draw(im, fonts, text, at, font="g11b", colour=(255, 255, 255), shadow=None, shadow_offset=(1, 1),
         anchor="c", valign="c"):
    """Draw text with pixel-exact (non anti-aliased) glyphs. at = (x, y) of the anchor point."""
    f = fonts[font]
    w, h, l, t = text_size(f, text)
    x, y = at
    x = x - w // 2 if anchor == "c" else x - w if anchor == "r" else x
    y = y - h // 2 if valign == "c" else y - h if valign == "b" else y
    x = max(0, min(x, im.width - w))   # labels at the picture edge stay whole
    y = max(0, min(y, im.height - h))
    layer = Image.new("L", im.size, 0)
    ImageDraw.Draw(layer).text((x - l, y - t), text, font=f, fill=255)
    lp = layer.load()
    px = im.load()
    cells = [(cx, cy) for cy in range(im.height) for cx in range(im.width) if lp[cx, cy] >= 128]
    if shadow is not None:
        sx, sy = shadow_offset
        for cx, cy in cells:
            if 0 <= cx + sx < im.width and 0 <= cy + sy < im.height and lp[cx + sx, cy + sy] < 128:
                px[cx + sx, cy + sy] = tuple(shadow) + (255,)
    for cx, cy in cells:
        px[cx, cy] = tuple(colour) + (255,)
    return x, y, w, h


# ---- what to change -------------------------------------------------------------------------------------------
# label: (erase box, colour test, Korean, anchor point, anchor, font)
DUNGEON_EXIT = [((276, 183, 309, 193), "dark", "나가기", (292, 188), "c", "g7")]

IMAGES = {
    "OP": [
        ((8, 90, 42, 99), "gold", "효과음", (25, 95), "c", "g9"),
        ((82, 90, 116, 99), "gold", "음악", (99, 95), "c", "g9"),
        ((160, 90, 200, 99), "gold", "그래픽", (178, 95), "c", "g9"),
        ((6, 124, 61, 141), "gold", "새 게임", (32, 132), "c", "g11b"),
        ((70, 124, 123, 141), "gold", "불러오기", (96, 132), "c", "g11b"),
        ((133, 124, 187, 141), "gold", "저장하기", (160, 132), "c", "g11b"),
        ((202, 122, 248, 142), "gold", "게임 종료", (224, 132), "c", "g11b"),
        ((263, 124, 314, 141), "gold", "계속하기", (288, 132), "c", "g11b"),
    ],
    "LOGBOOK": [
        ((118, 2, 190, 21), "dark", "일지", (154, 11), "c", "g11b"),
        ((38, 179, 79, 195), "dark", "인쇄", (58, 187), "c", "g11b"),
        ((261, 180, 298, 195), "dark", "닫기", (280, 187), "c", "g11b"),
    ],
    "AUTOMAP": [((243, 163, 283, 179), "dark", "닫기", (263, 171), "c", "g11b")],
    "CHARSTAT": [
        ((9, 51, 26, 59), "gold", "힘:", (25, 55), "r", "g7"),
        ((9, 59, 26, 67), "gold", "지능:", (25, 63), "r", "g7"),
        ((9, 67, 26, 75), "gold", "의지:", (25, 71), "r", "g7"),
        ((9, 75, 26, 83), "gold", "민첩:", (25, 79), "r", "g7"),
        ((9, 83, 26, 91), "gold", "속도:", (25, 87), "r", "g7"),
        ((9, 91, 26, 99), "gold", "인내:", (25, 95), "r", "g7"),
        ((9, 99, 26, 107), "gold", "매력:", (25, 103), "r", "g7"),
        ((9, 107, 26, 115), "gold", "행운:", (25, 111), "r", "g7"),
        ((55, 51, 86, 59), "gold", "피해:", (85, 55), "r", "g7"),
        ((47, 59, 86, 67), "gold", "매지카:", (85, 63), "r", "g7"),
        ((47, 67, 86, 75), "gold", "마법 방어:", (85, 71), "r", "g7"),
        ((61, 75, 86, 83), "gold", "명중:", (85, 79), "r", "g7"),
        ((57, 91, 86, 99), "gold", "체력:", (85, 95), "r", "g7"),
        ((49, 99, 86, 107), "gold", "카리스마:", (85, 103), "r", "g7"),
        ((107, 51, 145, 59), "gold", "최대 무게:", (144, 55), "r", "g7"),
        ((107, 75, 145, 83), "gold", "방어:", (144, 79), "r", "g7"),
        ((108, 91, 145, 99), "gold", "회복 보정:", (144, 95), "r", "g7"),
        ((16, 127, 45, 135), "gold", "체력:", (44, 131), "r", "g7"),
        ((14, 135, 45, 143), "gold", "지구력:", (44, 139), "r", "g7"),
        ((23, 143, 45, 151), "gold", "금화:", (44, 147), "r", "g7"),
        ((0, 157, 45, 167), "gold", "경험치:", (44, 163), "r", "g7"),
        ((20, 167, 45, 175), "gold", "레벨:", (44, 171), "r", "g7"),
        ((16, 180, 35, 190), "gold", "완료", (26, 185), "c", "g9"),
    ],
    "EQUIP": [
        ((103, 22, 128, 31), "gold", "레벨:", (127, 26), "r", "g7"),
        ((60, 39, 106, 48), "dark", "장비", (83, 43), "c", "g9"),
        ((12, 188, 31, 199), "gold", "나가기", (22, 193), "c", "g7"),
        ((64, 188, 104, 199), "gold", "주문서", (84, 193), "c", "g7"),
        ((136, 188, 156, 199), "gold", "버리기", (146, 193), "c", "g7"),
    ],
    "BONUS": [((3, 5, 46, 12), "gold", "보너스:", (4, 8), "l", "g7")],
}
for name in ("COLOSSUS", "CRYPT", "DAGOTHUR", "FANGLAIR", "GROVE", "LABRINTH", "MIRKWOOD", "TOWER"):
    IMAGES[name] = DUNGEON_EXIT

# ---- maps -----------------------------------------------------------------------------------------------------
P = {"HIGH ROCK": "하이 락", "HAMMERFELL": "해머펠", "SKYRIM": "스카이림", "MORROWIND": "모로윈드",
     "IMPERIAL PROVINCE": "제국 지방", "ELSWEYR": "엘스웨어", "VALENWOOD": "발렌우드", "BLACK MARSH": "블랙마쉬"}


def label(box, en, test="ink", font="g9"):
    """Map label: erase the English inside box (x0, y0, x1, y1 inclusive) and centre the Korean on it."""
    x0, y0, x1, y1 = box
    return ((max(0, x0 - 1), max(0, y0 - 1), min(320, x1 + 2), min(200, y1 + 2)), test, P.get(en, en),
            ((x0 + x1 + 1) // 2, (y0 + y1 + 1) // 2), "c", font)


MAP_EXIT = ((74, 167, 90, 196), "mint", "나|가|기", (81, 181), "c", "g7")
IMAGES.update({
    "TAMRIEL": [
        ((48, 1, 128, 20), "ink", "탐리엘", (89, 10), "c", "g11b"),
        ((200, 1, 264, 18), "ink", "제국", (232, 9), "c", "g11b"),
        label((55, 52, 93, 59), "HIGH ROCK", "red"),
        label((74, 76, 118, 83), "HAMMERFELL", "red"),
        label((144, 45, 173, 53), "SKYRIM", "red"),
        label((225, 86, 270, 92), "MORROWIND", "red"),
        label((135, 107, 213, 114), "IMPERIAL PROVINCE", "red"),
        label((150, 129, 182, 136), "ELSWEYR", "red"),
        label((109, 149, 152, 156), "VALENWOOD", "red"),
        label((218, 145, 268, 152), "BLACK MARSH", "red"),
        ((40, 150, 86, 167), "red", "서머셋\n아일즈", (63, 158), "c", "g9"),
        ((280, 189, 316, 198), "ink", "나가기", (298, 193), "c", "g7"),
    ],
    "HAMERFEL": [label((110, 9, 148, 15), "HIGH ROCK"), label((281, 6, 309, 12), "SKYRIM"),
                 label((240, 177, 317, 185), "IMPERIAL PROVINCE"), MAP_EXIT],
    "HIGHROCK": [label((287, 56, 315, 62), "SKYRIM"), label((196, 148, 240, 156), "HAMMERFELL"), MAP_EXIT],
    "IMPERIAL": [label((20, 20, 64, 28), "HAMMERFELL"), label((206, 1, 234, 7), "SKYRIM"),
                 label((272, 15, 317, 21), "MORROWIND"), label((53, 147, 95, 155), "VALENWOOD"),
                 label((149, 163, 180, 169), "ELSWEYR"), label((268, 180, 317, 188), "BLACK MARSH"), MAP_EXIT],
    "SKYRIM": [label((0, 30, 38, 36), "HIGH ROCK"), label((273, 30, 318, 38), "MORROWIND"),
               label((16, 154, 60, 162), "HAMMERFELL"), label((185, 188, 262, 196), "IMPERIAL PROVINCE"), MAP_EXIT],
    "MOROWIND": [label((3, 88, 31, 94), "SKYRIM"), label((2, 151, 79, 158), "IMPERIAL PROVINCE"),
                 label((180, 192, 229, 199), "BLACK MARSH"), MAP_EXIT],
    "ELSWEYR": [label((229, 10, 306, 18), "IMPERIAL PROVINCE"), label((19, 120, 61, 128), "VALENWOOD"), MAP_EXIT],
    "VALNWOOD": [label((60, 7, 137, 15), "IMPERIAL PROVINCE"), label((269, 40, 300, 46), "ELSWEYR"), MAP_EXIT],
    "BLAKMRSH": [label((120, 3, 165, 9), "MORROWIND"), label((6, 35, 83, 43), "IMPERIAL PROVINCE"), MAP_EXIT],
    "SUMERSET": [MAP_EXIT],
})

# Province name plates on the world map: the whole image is the text (grey face, olive shadow down-left).
PROVINCES = ["하이 락", "해머펠", "스카이림", "모로윈드", "서머셋\n아일즈", "발렌우드", "엘스웨어", "블랙마쉬", "제국 지방"]


# ---- story screens: main menu, quote, intro captions, backstory scrolls --------------------------------------
# The originals use a calligraphic face; DOSMyungjo (MIT) is the closest Korean bitmap serif. It is 16px wide per
# syllable, so the long scrolls use Galmuri11 instead.
INK = (48, 12, 12)


def parchment(p):   # dark-brown story text on parchment (the parchment itself is 165..174 red)
    return sum(p[:3]) < 285


def on_black(p):    # white / grey quote text on black
    return sum(p[:3]) > 30


def menu_ink(p):    # black menu text and its red first letter
    r, g, b = p[:3]
    return r + g + b < 240 or (r > 120 and r - g > 70)


def red_initial(p):  # red illuminated capital and its dark-red edge
    r, g, b = p[:3]
    return r > 100 and r - g > 60


STORY_TESTS = {"parchment": parchment, "on_black": on_black, "menu": menu_ink, "red": red_initial}


def B(box, text, font="dm", align="l", pitch=16, colour=INK, shadow=None, indent=None, first=None):
    """A text block. text: '\n' forces a break, lines are also word-wrapped to the box width.
    indent: {line index: (x0, x1)} for lines that must avoid something (the illuminated capital).
    first: colour of the first syllable (the menu's red capital)."""
    return dict(box=box, text=text, font=font, align=align, pitch=pitch, colour=colour, shadow=shadow,
                indent=indent or {}, first=first)


STORY = {
    "INTRO01": dict(erase=[(14, 24, 150, 108)], test="parchment",
                    blocks=[B((16, 26, 150, 108), "탐리엘의 황제\n우리엘 셉팀\n7세가 근위대장\n탈린과 함께\n서 있다.")]),
    "INTRO02": dict(erase=[(25, 52, 200, 122)], test="parchment",
                    blocks=[B((28, 56, 198, 122), "제국의 전투 마법사\n제거 탄이 반역의\n소문이 있다며\n그들을 불러들였다...")]),
    "INTRO03": dict(erase=[(22, 22, 130, 42), (22, 40, 92, 58)], test="parchment",
                    blocks=[B((24, 24, 130, 58), "황제는\n배신당하고...")]),
    "INTRO04": dict(erase=[(158, 28, 290, 78)], test="parchment",
                    blocks=[B((160, 30, 300, 78), "탄이 고른\n다른 차원으로\n끌려간다...")]),
    "INTRO05": dict(erase=[(14, 20, 276, 35), (14, 35, 232, 52)], test="parchment",
                    blocks=[B((16, 22, 234, 52), "몇 달의 준비 끝에 제거 탄이\n옥좌를 차지한다...")]),
    "INTRO06": dict(erase=[(18, 23, 142, 37), (18, 37, 154, 54), (18, 54, 137, 71), (18, 73, 80, 88),
                           (98, 130, 319, 170)], test="parchment",
                    blocks=[B((20, 24, 165, 88), "한때 탄의 제자였던\n리아 실메인은\n전투 마법사의\n반역을",
                              indent={0: (20, 165), 1: (20, 160), 2: (20, 135), 3: (20, 100)}),
                            B((100, 134, 316, 170), "원로회에 알리기도 전에\n붙잡히고 만다...", align="r")]),
    "INTRO07": dict(erase=[(20, 22, 234, 38), (20, 40, 184, 55), (20, 57, 150, 70), (20, 72, 110, 86),
                           (20, 88, 104, 104)], test="parchment",
                    blocks=[B((20, 23, 234, 104), "마법의 정수를 조종하며\n탄은 진짜 황제의 자리를\n빼앗아 알려진\n땅을 다스릴\n준비한다...")]),
    "INTRO08": dict(erase=[(16, 22, 162, 36), (16, 38, 145, 52), (16, 54, 115, 66), (16, 70, 85, 82)],
                    test="parchment",
                    blocks=[B((18, 24, 164, 82), "제국 마법사는\n곧바로 하수인들을\n불러 모은다...")]),
    "INTRO09": dict(erase=[(22, 22, 170, 72)], test="parchment",
                    blocks=[B((24, 24, 172, 74), "그들을 뒤틀린\n황제 근위대로\n바꾸어 놓는다...")]),
    "SCROLL01": dict(erase=[(76, 24, 319, 75), (14, 74, 319, 182)], test="parchment",
                     initial=((27, 26, 74, 72), "수"),
                     blocks=[B((18, 27, 312, 182),
                               "세기 동안 여러 세력이 사소한 전쟁과 국경 분쟁으로 다투었으나, 2시대 896년 "
                               "타이버 셉팀이 맞서는 이들을 모두 짓밟고 권력을 쥐어 스스로 황제임을 선포했다. "
                               "그러나 오랜 전쟁의 상처는 백성에게 고스란히 남았다. 엘프어로 '새벽의 "
                               "아름다움'을 뜻하는 탐리엘이라는 이름은 고통에 찬 입술에서 좀처럼 나오지 않았고 "
                               "이내 잊혔다. 삶과 죽음이",
                               font="g11", pitch=15, indent={0: (80, 312), 1: (80, 312), 2: (80, 312)})]),
    "SCROLL02": dict(erase=[(14, 20, 319, 182)], test="parchment",
                     blocks=[B((20, 24, 312, 182),
                               "날마다 던져지는 한 동전의 양면과도 같은 곳에서, 알려진 세계의 사람들은 슬픔의 "
                               "땅을 아레나라 부르기 시작했다...\n"
                               "  타이버 셉팀이 권력을 잡고 평화를 지킨 지 492년, 아레나 땅에 새로운 위협이 "
                               "닥쳤다. 황제 우리엘 셉팀 7세는 마흔세 번째 생일을 맞았다. 그러나 시기하는 "
                               "마음들이 옥좌를 탐내며 그의 몰락을 꾀하고 있다.",
                               font="g11", pitch=15)]),
    "SCROLL03": dict(erase=[(14, 20, 312, 76)], test="parchment",
                     blocks=[B((24, 24, 308, 76),
                               "희망은 죽음의 날개를 타고 날아온다고 한다. 그러니 준비하라. 엘더 스크롤이 "
                               "예언했듯, 그대의 모험은 바로 여기서 시작되리라...", font="g11", pitch=15)]),
    "MENU": dict(erase=[(94, 49, 241, 66), (94, 104, 241, 120), (146, 149, 188, 165)], test="menu",
                 blocks=[B((70, 50, 250, 66), "게임 불러오기", align="c", first=(174, 24, 16)),
                         B((70, 105, 250, 121), "새 게임 시작", align="c", first=(174, 24, 16)),
                         B((70, 150, 250, 166), "나가기", align="c", first=(174, 24, 16))]),
    "QUOTE": dict(erase=[(0, 30, 320, 170)], test="on_black",
                  blocks=[B((0, 42, 320, 80), "최고의 기술은\n살아남은 자들이 전한다...", align="c", pitch=18,
                            colour=(238, 238, 238), shadow=(72, 72, 72)),
                          B((0, 117, 320, 160), "- 검술의 대가, 가이덴 신지\n1시대 947년", align="c", pitch=20,
                            colour=(238, 238, 238), shadow=(72, 72, 72))]),
}


def wrap(font, text, width_of):
    """Word-wrap text; width_of(i) gives the usable width of line i."""
    out = []
    for para in text.split("\n"):
        line = ""
        for word in para.split(" "):
            cand = word if not line else line + " " + word
            if line and font.getlength(cand) > width_of(len(out)):
                out.append(line)
                line = word
            else:
                cand_ok = cand
                line = cand_ok
        out.append(line)
    return out


def put_text(im, font, text, x, y, colour, shadow=None):
    """Draw one line with its em box top at y (so every line of a block sits on the same grid)."""
    layer = Image.new("L", im.size, 0)
    ImageDraw.Draw(layer, "L").text((x, y), text, font=font, fill=255)
    lp, px = layer.load(), im.load()
    cells = [(cx, cy) for cy in range(max(0, y - 2), min(im.height, y + 40))
             for cx in range(im.width) if lp[cx, cy] >= 128]
    if shadow:
        for cx, cy in cells:
            if cx + 1 < im.width and cy + 1 < im.height and lp[cx + 1, cy + 1] < 128:
                px[cx + 1, cy + 1] = shadow + (255,)
    for cx, cy in cells:
        px[cx, cy] = colour + (255,)


def build_story(src, fonts, out):
    made = []
    for name, spec in STORY.items():
        im = load(src, name)
        rng = random.Random(name)
        test = STORY_TESTS[spec["test"]]
        for box in spec["erase"]:
            erase(im, box, test, rng=rng)
        if "initial" in spec:
            box, ch = spec["initial"]
            erase(im, box, red_initial, rng=rng)
            f = fonts["dm32"]
            w = f.getlength(ch)
            put_text(im, f, ch, (box[0] + box[2]) // 2 - int(w) // 2, (box[1] + box[3]) // 2 - 16,
                     (174, 24, 16), shadow=(72, 12, 8))
        for b in spec["blocks"]:
            f = fonts[b["font"]]
            x0, y0, x1, y1 = b["box"]

            def span(i, b=b, x0=x0, x1=x1):
                return b["indent"].get(i, (x0, x1))
            lines = wrap(f, b["text"], lambda i: span(i)[1] - span(i)[0])
            if y0 + len(lines) * b["pitch"] > y1 + 4:
                print("WARNING %s: %d lines do not fit in %s" % (name, len(lines), b["box"]))
            for i, ln in enumerate(lines):
                lx0, lx1 = span(i)
                w = int(f.getlength(ln))
                if w > lx1 - lx0:
                    print("WARNING %s: line too wide (%d > %d): %s" % (name, w, lx1 - lx0, ln))
                x = lx0 if b["align"] == "l" else lx1 - w if b["align"] == "r" else (lx0 + lx1 - w) // 2
                y = y0 + i * b["pitch"]
                if b["first"]:
                    head = ln[0]
                    put_text(im, f, head, x, y, b["first"])
                    put_text(im, f, ln[1:], x + int(f.getlength(head)), y, b["colour"], b["shadow"])
                else:
                    put_text(im, f, ln, x, y, b["colour"], b["shadow"])
        im.save(os.path.join(out, name + ".png"))
        made.append(name)
    return made


def load(src, name):
    w, h = map(int, open(os.path.join(src, name + ".txt")).read().split())
    return Image.frombytes("RGBA", (w, h), open(os.path.join(src, name + ".rgba"), "rb").read())


def build(src, fonts, out):
    made = []
    for name, edits in IMAGES.items():
        im = load(src, name)
        rng = random.Random(name)
        plan = []
        for box, test, ko, at, anchor, font in edits:
            fn = make_test(test, im, box)
            plan.append((sample_colour(im, box, fn), box, test, ko, at, anchor, font))
            erase(im, box, fn, rng=rng)
        for colour, box, test, ko, at, anchor, font in plan:
            # The small 7px labels have no shadow in the original; the bigger button text and the red
            # Tamriel names have a dark one.
            shadow = (tuple(max(0, int(c * 0.45)) for c in colour)
                      if test in ("gold", "red") and font != "g7" else None)
            if "|" in ko:  # vertical text, one syllable per line (map EXIT button)
                chars = ko.split("|")
                step = 8
                top = at[1] - step * len(chars) // 2
                for k, ch in enumerate(chars):
                    draw(im, fonts, ch, (at[0], top + k * step), font=font, colour=colour, anchor="c", valign="t")
                continue
            lines = ko.split("\n")
            step = text_size(fonts[font], "가")[1] + 2
            for k, ln in enumerate(lines):
                y = at[1] + (k - (len(lines) - 1) / 2) * step
                draw(im, fonts, ln, (at[0], int(round(y))), font=font, colour=colour, shadow=shadow, anchor=anchor)
        im.save(os.path.join(out, name + ".png"))
        made.append(name)
    for i, ko in enumerate(PROVINCES):
        name = "OUTPROV_%03d" % i
        im = load(src, name)
        face = (130, 138, 146)
        shade = (93, 85, 36)
        px = im.load()
        cols = [px[x, y][:3] for y in range(im.height) for x in range(im.width) if px[x, y][3]]
        if cols:
            cols.sort(key=sum)
            face, shade = cols[-1], cols[0]
        # The map centres the plate on the province using the texture size, so the plate may grow to fit.
        lines = ko.split("\n")
        f = fonts["g9"]
        sizes = [text_size(f, ln) for ln in lines]
        w = max(sz[0] for sz in sizes) + 2
        line_h = max(sz[1] for sz in sizes) + 2
        im = Image.new("RGBA", (w, line_h * len(lines)), (0, 0, 0, 0))
        for k, ln in enumerate(lines):
            draw(im, fonts, ln, (w // 2 + 1, k * line_h), font="g9", colour=face, shadow=shade, shadow_offset=(-1, 1),
                 anchor="c", valign="t")
        im.save(os.path.join(out, name + ".png"))
        made.append(name)
    return made


def main():
    src, galmuri, out = sys.argv[1:4]
    os.makedirs(out, exist_ok=True)
    fonts = {k: ImageFont.truetype(os.path.join(galmuri, v), FONT_SIZES[k]) for k, v in FONT_FILES.items()}
    for f in fonts.values():
        f.fontmode = "1"  # pixel-exact, no anti-aliasing
    dos = os.path.join(os.path.dirname(os.path.abspath(galmuri)), "DOSMyungjo", "DOSMyungjo.ttf")
    fonts["dm"] = ImageFont.truetype(dos, 16)
    fonts["dm32"] = ImageFont.truetype(dos, 32)
    for k in ("dm", "dm32"):
        fonts[k].fontmode = "1"
    made = build(src, fonts, out) + build_story(src, fonts, out)
    print(len(made), "images ->", out)
    if "--preview" in sys.argv:
        prev = sys.argv[sys.argv.index("--preview") + 1]
        tiles = []
        for n in made:
            a = load(src, n)
            b = Image.open(os.path.join(out, n + ".png"))
            t = Image.new("RGBA", (a.width * 2 + 4, a.height), (255, 0, 255, 255))
            t.alpha_composite(a, (0, 0))
            t.alpha_composite(b, (a.width + 4, 0))
            tiles.append(t)
        W = max(t.width for t in tiles)
        sheet = Image.new("RGBA", (W, sum(t.height + 4 for t in tiles)), (40, 0, 40, 255))
        y = 0
        for t in tiles:
            sheet.alpha_composite(t, (0, y))
            y += t.height + 4
        sheet.resize((sheet.width * 2, sheet.height * 2), Image.NEAREST).save(prev)


if __name__ == "__main__":
    main()
