"""Generate Korean names for composed settlement buildings (taverns, equipment shops, temples).

Arena Rebuilt builds these names from fixed word lists (ArenaSettlementBuildingNameAuthorityV01):
  tavern    = prefix + " " + suffix              (literal, every combination listed)
  equipment = prefix + " " + suffix              (prefixes with the owner's first name become patterns)
  temple    = prefix + " " + suffix              (literal)
Run:  py -3 -I -X utf8 tools/gen_names.py package/ui/ko_names.json
"""
import json
import sys

TAVERN_PREFIX = {
    "Green": "초록", "Black": "검은", "Red": "붉은", "Blue": "푸른", "Gold": "황금", "White": "하얀",
    "Silver": "은빛", "Crimson": "진홍", "Dirty": "더러운", "Haunted": "유령 들린", "Flying": "나는",
    "Dancing": "춤추는", "Laughing": "웃는", "Restless": "잠 못 드는", "King's": "왕의", "Queen's": "여왕의",
    "Thirsty": "목마른", "Unfortunate": "불운한", "Lucky": "행운의", "Devil's": "악마의", "Rusty": "녹슨",
    "Howling": "울부짖는", "Screaming": "비명 지르는",
}
TAVERN_LAND = {
    "Griffin": "그리핀", "Dragon": "용", "Golem": "골렘", "Goblin": "고블린", "Ogre": "오우거", "Giants": "거인들",
    "Djinn": "지니", "Wolf": "늑대", "Huntsman": "사냥꾼", "Mug": "머그잔", "Cup": "술잔", "Dagger": "단검",
    "Skull": "해골", "Sword": "검", "Guard": "경비병", "Dungeon": "던전", "Pit": "구덩이", "Helm": "투구",
    "Chasm": "협곡", "Castle": "성", "Jug": "주전자", "Eagle": "독수리", "Bird": "새",
}
TAVERN_SEA = {
    "Sailor's": "선원", "Ship": "배", "Galley": "갤리선", "Wharf": "부두", "Pier": "잔교", "Serpent": "바다뱀",
    "Anchor": "닻", "Crow's Nest": "망대", "Tide": "물결", "Mug": "머그잔", "Cup": "술잔", "Dagger": "단검",
    "Skull": "해골", "Cutlass": "커틀러스", "Saber": "사브르", "Treasure": "보물", "Locker": "궤짝",
    "Chest": "상자", "Port": "항구", "Noose": "올가미", "Gibbet": "교수대", "Gull": "갈매기",
    "Albatross": "앨버트로스",
}
# "%ef"/"%n" = shop owner's first name -> pattern hole {0}. "The %ct" uses the settlement class word.
EQUIP_PREFIX = {
    "%ef's": "{0}의", "%n's": "{0}의", "The City": "도시", "The Town": "마을", "The Village": "촌락",
    "The Settlement": "정착지", "The Essential": "필수", "Used": "중고", "The Practical": "실용",
    "The Adventurer's": "모험가의", "Rare": "희귀품", "%ef's Finest": "{0}의 최고급", "New": "신품",
    "Unearthed": "발굴품", "Vintage": "골동품", "The Emperor's": "황제의", "Elite": "정예",
    "Bargain": "염가", "%ef's General": "{0}의 종합", "The Basic": "기본", "The Wyrm's": "용의",
    "%ef's Professional": "{0}의 전문", "%ef's Quality": "{0}의 고급",
}
EQUIP_SUFFIX = {
    "Supply Store": "보급품 상점", "Gear Store": "장비 상점", "Equipment Store": "장비점", "Sundries": "잡화점",
    "Weaponry Store": "무기점", "Tool Store": "도구점", "Accouterments": "장구점", "Provisions": "식료품점",
    "Merchandise": "상회", "Armaments": "무구점",
}
TEMPLE = {
    "Order of the": ("{} 교단", {"Red Rose": "붉은 장미", "One Prophet": "유일한 예언자", "Golden Tomb": "황금 무덤",
                                 "Knights of Hope": "희망의 기사", "Gentle Hand": "온화한 손"}),
    "Brotherhood of": ("{} 형제단", {"Mercy": "자비", "Faith": "신앙", "Charity": "자선", "War": "전쟁",
                                    "Justice": "정의", "Temperance": "절제", "the One": "유일신", "Seth": "세스",
                                    "Gideon": "기디언"}),
    "Conclave of": ("{} 비밀회의", {"Mercy": "자비", "Faith": "신앙", "Charity": "자선", "Justice": "정의",
                                   "Temperance": "절제", "the One": "유일신", "Truth": "진리", "Solitude": "고독",
                                   "Baal": "바알", "Riana": "리아나"}),
}


DUNGEON_KIND = {"Mines": "광산", "Dungeon": "던전", "Cavern": "동굴", "Labyrinth": "미궁",
                "Catacombs": "지하 묘지", "Hole": "굴", "Crypt": "묘실", "Fortress": "요새"}

SHARED_WITH_ITEMS = {("Silver", "Dagger"), ("Silver", "Saber")}


def main(out):
    table = {}
    for p_en, p_ko in TAVERN_PREFIX.items():
        for s_en, s_ko in {**TAVERN_LAND, **TAVERN_SEA}.items():
            if (p_en, s_en) in SHARED_WITH_ITEMS:
                continue  # same English as an item name; the item translation (ko_items.json) is used
            table["ko:%s %s" % (p_en, s_en)] = "%s %s" % (p_ko, s_ko)
    for p_en, p_ko in EQUIP_PREFIX.items():
        for s_en, s_ko in EQUIP_SUFFIX.items():
            en = "%s %s" % (p_en.replace("%ef", "{0}").replace("%n", "{0}"), s_en)
            ko = "%s %s" % (p_ko, s_ko)
            table[("kofmt:" if "{0}" in en else "ko:") + en] = ko
    for p_en, (fmt, sufs) in TEMPLE.items():
        for s_en, s_ko in sufs.items():
            table["ko:%s %s" % (p_en, s_en)] = fmt.format(s_ko)
    # Fixed world locations (cities, towns, villages, named dungeons): tools/tr/places.tsv.
    import os
    places = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tr", "places.tsv")
    for line in open(places, encoding="utf-8"):
        line = line.rstrip("\n")
        if line and not line.startswith("#"):
            en, ko = line.split("\t")
            table["ko:" + en] = ko
    # Procedural quest dungeons (ArenaQuestDungeonNameRuntimeV01): "<Kind> of <Name>", "<Name>'s <Kind>",
    # "<Creature>'s Lair". The random name stays as generated.
    for k_en, k_ko in DUNGEON_KIND.items():
        table["kofmt:%s of {0}" % k_en] = "{0} %s" % k_ko
        table["kofmt:{0}'s %s" % k_en] = "{0}의 %s" % k_ko
    table["kofmt:{0}'s Lair"] = "{0}의 소굴"
    # Settlement-class words the game also draws on their own.
    table.update({"ko:City": "도시", "ko:Town": "마을", "ko:Village": "촌락", "ko:Settlement": "정착지"})
    with open(out, "w", encoding="utf-8") as f:
        json.dump(table, f, ensure_ascii=False, indent=1)
    print(len(table), "entries ->", out)


if __name__ == "__main__":
    main(sys.argv[1])
