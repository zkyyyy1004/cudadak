<p align="center"><img src="src/chara.png" width="140"></p>

<h1 align="center">쿠다닥</h1>
<p align="center">키보드 · 마우스 누를 때마다 기분 좋은 소리가 나는 프로그램 (윈도우 · Mac)</p>

<p align="center">
<a href="https://github.com/zkyyyy1004/cudadak/raw/main/download/Cudadak.zip"><b>⬇️ 윈도우 다운로드</b></a>
&nbsp;·&nbsp;
<a href="https://github.com/zkyyyy1004/cudadak/raw/main/download/Cudadak-mac.zip"><b>🍎 Mac 다운로드</b></a>
</p>

<p align="center"><img src="docs/screenshot.png" width="300"></p>

## 이런 게 돼요

- **키보드 소리 20종**: 갈축, 크림, 바다소금, 알파카, 홀리판다, 토프레, 청축 … 그리고 동물 친구 말소리, 퐁퐁, 마림바, 오르골, 버블, 물방울
- **마우스 소리 16종**: 소프트 톡, 나무, 진짜 마우스, 톡톡, 뽀옥, 유리 땡 …
- ◀ ▶ 버튼으로 소리를 넘기면서 바로 미리듣기
- 키보드 / 마우스 **볼륨 따로** 조절
- PC 켜면 자동 실행
- **윈도우 · Mac** 둘 다 돼요

## 설치 방법 (윈도우)

1. 위의 **윈도우 다운로드**를 눌러 `Cudadak.zip`을 받아요
2. 우클릭 → **압축 풀기** (zip 안에서 바로 실행하면 안 돼요!)
3. `Cudadak.exe` 더블클릭

> ⚠️ **"Windows의 PC 보호" 파란 창이 뜨면** → **추가 정보** → **실행**
>
> 개인이 만든 프로그램이라 인증서(서명)가 없어서 뜨는 경고예요.
> 키 입력을 감지하는 프로그램이라 일부 백신이나 카페 검사기가 오해하기도 해요.
> 쿠다닥은 키 입력을 **소리 내는 데만** 쓰고, 어디에도 저장하거나 보내지 않아요.
> 못 믿겠다면 [`src/Cudadak.cs`](src/Cudadak.cs) (Mac은 [`mac/Cudadak.swift`](mac/Cudadak.swift))에서 코드를 전부 확인할 수 있어요.

<p align="center"><img src="docs/howto.png" width="480"></p>


## 설치 방법 (Mac)

macOS 13 (Ventura) 이상, M1~M4 · 인텔 Mac 모두 돼요.

1. 위의 **🍎 Mac 다운로드**를 눌러 `Cudadak-mac.zip`을 받고 더블클릭해서 압축을 풀어요 (사파리는 자동으로 풀려요)
2. 나온 **Cudadak** 앱을 **응용 프로그램** 폴더로 옮겨요
3. 앱을 더블클릭 → "열 수 없습니다" 창이 뜨면 **완료**를 눌러 닫아요 (휴지통으로 이동 ❌)
4. **시스템 설정 → 개인정보 보호 및 보안** 맨 아래에서 **그래도 열기** → **열기** (암호 / Touch ID)
   - **"App Store에서 다운로드한 항목이 아니기 때문에 열 수 없습니다"** 창이 뜨면: **확인**으로 닫고 → **개인정보 보호 및 보안 → 보안** 칸의 "다음에서 다운로드한 응용 프로그램 허용"을 **App Store 및 확인된 개발자**로 바꾼 뒤 → 바로 아래 **그래도 열기**
5. "손쉬운 사용" 권한을 물어보면 **시스템 설정 열기** → **쿠다닥** 스위치를 켜요

> 손쉬운 사용 권한이 있어야 다른 앱에서 키보드를 칠 때도 소리가 나요. 켜면 바로 적용돼요.

<p align="center"><img src="docs/howto-mac.png" width="480"></p>

## 사용법

- **◀ ▶**로 소리를 넘기고, 가운데 이름을 누르면 전체 목록에서 골라요
- 창을 닫아도 꺼지지 않아요
  - 윈도우: 오른쪽 아래 **트레이**에 숨어요 → 완전히 끄기: 아이콘 **우클릭 → 종료**
  - Mac: 위쪽 **메뉴 막대**의 캐릭터 아이콘에 숨어요 → 완전히 끄기: 아이콘 → **종료**
- 내 소리 추가하기 (윈도우): `sounds` 폴더 안에 새 폴더를 만들고 `key1.wav`, `key2.wav` …, `space.wav`, `enter.wav`를 넣은 다음 **⋯ → 소리 다시 불러오기** (16bit wav)

## 직접 빌드하기

- 윈도우: 설치할 것 없이 윈도우에 들어 있는 C# 컴파일러로 빌드돼요. `build.bat`을 더블클릭하면 `Cudadak.exe`가 만들어져요.
- Mac: `mac/build.sh` (Xcode 명령어 도구 필요). `mac/` 폴더가 바뀌면 GitHub Actions가 자동으로 `download/Cudadak-mac.zip`을 새로 만들어요.

## 라이선스

- 코드: MIT ([LICENSE](LICENSE))
- 소리: [LICENSE-sounds.txt](LICENSE-sounds.txt) — 녹음 소리는 kbsim(MIT), Kenney(CC0)이고 나머지는 직접 만든 소리라 방송 · 영상에 자유롭게 써도 돼요
- 캐릭터 이미지는 쿠즈키 소유예요

---
made by 쿠즈키 · [YouTube @즈키쿠](https://www.youtube.com/@즈키쿠) · [치지직](https://chzzk.naver.com/25d498f6a601853e6b1d16d2e7884494) · [네이버 카페](https://cafe.naver.com/findzky)
