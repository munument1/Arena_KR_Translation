"""Generate Korean item names.

Arena Rebuilt composes an item name in ArenaSourceItemPresentationV01.DisplayName:
  [Material " "] base name [" of " effect]
Base names come from the item registry the game builds from ACD.EXE (dump with
`Verify --items acd.bin items.json`); materials and effect suffixes are fixed lists in that class.
  material + base -> literal entries (every combination)
  "<x> of <effect>" -> pattern "{0} of <effect>" = "<효과>의 {0}"
Run:  py -3 -I -X utf8 tools/gen_items.py package/ui/ko_items.json
"""
import json
import sys

MATERIAL = {"Iron": "철", "Steel": "강철", "Silver": "은", "Elven": "엘프", "Dwarven": "드워프",
            "Mithril": "미스릴", "Adamantium": "아다만티움", "Ebony": "흑단"}
WEAPON = {"Staff": "지팡이", "Dagger": "단검", "Shortsword": "숏소드", "Broadsword": "브로드소드",
          "Saber": "사브르", "Longsword": "롱소드", "Claymore": "클레이모어", "Tanto": "탄토",
          "Wakizashi": "와키자시", "Katana": "카타나", "Dai-Katana": "다이카타나", "Mace": "메이스",
          "Flail": "도리깨", "War Hammer": "워해머", "War Axe": "전투 도끼", "Battle Axe": "배틀액스",
          "Short Bow": "단궁", "Long Bow": "장궁"}
ARMOR_KIND = {"Chain": "사슬", "Leather": "가죽", "Plate": "판금"}
ARMOR_PIECE = {"Cuirass": "흉갑", "Gauntlets": "건틀릿", "Greaves": "각반", "Pauldron (L)": "견갑(왼쪽)",
               "Pauldron (R)": "견갑(오른쪽)", "Helm": "투구", "Boots": "장화"}
SHIELD = {"Buckler": "버클러", "Round Shield": "원형 방패", "Kite shield": "카이트 방패",
          "Tower shield": "타워 방패"}
OTHER = {"Gold": "금화", "Ruby Key": "루비 열쇠", "Mark": "표식", "Bracelet": "팔찌", "Crystal": "수정",
         "Belt": "허리띠", "Bracers": "팔보호구", "Torc": "토크 목걸이", "Ring": "반지", "Amulet": "부적"}
EFFECT = {
    "Wizard's Fire": "마법사의 불꽃", "Shocking": "감전", "Curse": "저주", "Far Silence": "원거리 침묵",
    "Poison Dart": "독침", "Fireball": "화염구", "Ice Storm": "얼음 폭풍", "Lightning": "번개",
    "Pitfall": "함정", "Fire Storm": "화염 폭풍", "Firestorm": "화염 폭풍", "Life Steal": "생명력 흡수",
    "Toxic Cloud": "독구름", "Paralyzation": "마비", "Wildfire": "들불", "Free Action": "행동 자유",
    "Stamina": "지구력", "Sanctuary": "성역", "Shielding": "보호막", "Healing": "치유",
    "Levitation": "공중 부양", "Force Bolt": "역장 화살", "Force Wall": "역장 벽", "Silence": "침묵",
    "Passwall": "벽 통과", "Light": "빛", "Wanderlight": "떠도는 빛", "Wizard Lock": "마법 자물쇠",
    "Opening": "열림", "Cure Poison": "해독", "Heal True": "완전 치유", "Purification": "정화",
    "Strength": "힘", "Intelligence": "지능", "Willpower": "의지력", "Agility": "민첩", "Speed": "속도",
    "Endurance": "인내력", "Personality": "매력", "Luck": "행운", "Shock Resistance": "전격 저항",
    "Will": "의지", "Fire Resistance": "화염 저항", "Frost Resistance": "냉기 저항", "Jumping": "도약",
    "Invisibility": "투명화", "Spell Reflection": "주문 반사", "Regeneration": "재생",
}


def main(out):
    bases = dict(WEAPON)
    for k_en, k_ko in ARMOR_KIND.items():
        for p_en, p_ko in ARMOR_PIECE.items():
            bases["%s %s" % (k_en, p_en)] = "%s %s" % (k_ko, p_ko)
    bases.update(SHIELD)
    table = {}
    for en, ko in {**bases, **OTHER}.items():
        table["ko:" + en] = ko
    for m_en, m_ko in MATERIAL.items():
        for en, ko in bases.items():
            table["ko:%s %s" % (m_en, en)] = "%s %s" % (m_ko, ko)
    for m_en, m_ko in MATERIAL.items():  # jewelry also carries a material: "Elven Torc"
        for en, ko in OTHER.items():
            if en not in ("Gold", "Ruby Key", "Mark", "Crystal"):
                table["ko:%s %s" % (m_en, en)] = "%s %s" % (m_ko, ko)
    for e_en, e_ko in EFFECT.items():
        table["kofmt:{0} of %s" % e_en] = "%s의 {0}" % e_ko
    with open(out, "w", encoding="utf-8") as f:
        json.dump(table, f, ensure_ascii=False, indent=1)
    print(len(table), "entries ->", out)


if __name__ == "__main__":
    main(sys.argv[1])
