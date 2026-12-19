# Arena Rebuilt 한국어 패치 (비공식)

[Arena Rebuilt](https://traindontstop.itch.io/) 1.0.x용 비공식 한국어 모드입니다.
게임 파일은 건드리지 않고, 게임의 공식 모드 기능(`.armod`)으로 로드됩니다.

> 상태: 0.2.0 (베타). UI·대화·퀘스트·던전 문구·아이템·지명·UI 이미지 번역, 게임 내 검수 진행 중.
> 수수께끼의 답은 게임이 영어로 비교하므로 영어로 입력해야 합니다.

## 설치
1. `kr.korean-language.armod`를
   `%USERPROFILE%\AppData\LocalLow\TrainDontStop\Arena Rebuilt\Mods` 에 넣습니다.
2. 게임 실행 → **MODS** → *Korean Language* 선택 → **TOGGLE** → **RELOAD**.

## 동작 방식
- 모드 DLL(`src/ArenaKR`)이 내장한 Harmony 2.3.6으로 게임의 비트맵 폰트(`ArenaClassicBitmapFontV01`)와
  텍스트 그리기 함수를 패치합니다.
- 한글 글리프는 갈무리(Galmuri) 7/9/11을 원본 폰트 높이에 맞춰 미리 구운 `hangul.krfn`에서 그립니다.
- 번역은 `package/ui/*.json`의 `"ko:<영어>": "<한국어>"`, 조립 문장은 `"kofmt:<{0} 패턴>"`.
- UI 이미지는 `package/assets/textures/<원본 이름>.png`로 교체할 수 있습니다.
- 번역되지 않은 화면 문자열은 `...\Arena Rebuilt\ArenaKR-untranslated.txt`에 모입니다.

## 폴더
| 경로 | 내용 |
|---|---|
| `src/ArenaKR` | 모드 DLL 소스 (netstandard2.1) |
| `package/` | armod에 들어가는 파일 (mod.json, ui/*.json, 라이선스) |
| `tools/tr/` | 번역 원본: `gs_*.tsv`(번호→한국어), `patterns.tsv`, `glossary.md`(용어집) |
| `tools/apply_tr.py` | 번역 원본 → `package/ui/ko_ui.json` |
| `tools/extract_ui_strings.py` | 디컴파일 코드에서 UI 문자열 추출 |
| `tools/bake_hangul.py` | 갈무리 TTF → `hangul.krfn` |
| `extract/` | 추출된 영어 문자열 목록 (`worklist.txt` 번호가 `gs_*.tsv`의 기준) |

## 빌드
필요: .NET SDK 9, Python 3 + Pillow, 게임 설치본(참조 DLL).

```powershell
py -3 -I -X utf8 tools/apply_tr.py extract/worklist.txt tools/tr package/ui/ko_ui.json
.\build.ps1 -Install          # -Bake: 글리프 다시 굽기 (fonts/Galmuri-v2.40.4 필요; 이미지 생성은 fonts/DOSMyungjo/DOSMyungjo.ttf도 필요)
```

## 라이선스
- 이 저장소의 코드와 한국어 번역: [MIT](LICENSE).
- 갈무리 폰트: SIL Open Font License 1.1 (Lee Minseo) — `package/LICENSE-Galmuri-OFL.txt`.
- DOS명조(DOSMyungjo): MIT (이담허, https://github.com/hurss/fonts) — 인트로·메인 메뉴 이미지의 한글. `package/LICENSE-DOSMyungjo-MIT.txt`.
- Harmony: MIT.
- Arena Rebuilt 및 The Elder Scrolls: Arena 의 저작권은 각 권리자에게 있습니다. 이 저장소는 게임 파일이나 디컴파일 코드를 포함하지 않습니다.
- 용어 표기는 [Skyrim_Translator_v6 기본용어집](https://github.com/servaltullius/Skyrim_Translator_v6)을 참고했습니다.
