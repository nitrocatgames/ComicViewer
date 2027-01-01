# ComicViewer

Windows, macOS, Linux에서 웹 만화를 두 장씩 읽는 .NET 10 및 Avalonia 데스크톱 앱입니다. 지원하는 사이트의 작품 목록 주소를 입력하고 **목록 열기**를 누른 뒤 왼쪽에서 회차를 선택하세요.

## 2.0 사전 릴리즈 설치

[릴리즈](https://github.com/nitrocatgames/ComicViewer/releases)에서 운영체제와 CPU에 맞는 압축 파일을 받으세요. .NET 런타임이 포함되어 있습니다. 실행 파일과 라이브러리를 같은 폴더에 두세요.

| 운영체제 | 파일명에 포함된 플랫폼 | 압축 해제 후 실행 |
| --- | --- | --- |
| Windows 64비트 | win-x64 | win-x64 폴더의 ComicViewer.exe |
| Mac Apple Silicon | osx-arm64 | ComicViewer.app |
| Mac Intel | osx-x64 | ComicViewer.app |
| Linux Intel 또는 AMD 64비트 | linux-x64 | ./ComicViewer/ComicViewer |
| Linux ARM 64비트 | linux-arm64 | ./ComicViewer/ComicViewer |

Windows에서 실행 테스트를 진행했습니다. macOS와 Linux는 크로스 빌드로, 실제 데스크톱에서 검증이 필요합니다. Windows 배포용 서명과 Apple Developer ID 서명 및 공증이 없어 실행이 제한될 수 있습니다. Linux에서는 glibc 기반 데스크톱과 한글 글꼴이 필요합니다. [Linux 시스템 의존성](https://docs.avaloniaui.net/docs/deployment/linux)을 참고하세요.

## 읽기

- **폴더 열기**로 다운로드한 작품 폴더나 개별 회차 폴더를 선택하세요. 주소창에 폴더의 전체 경로를 붙여 넣어도 됩니다. 선택한 폴더부터 하위 3단계까지 이미지가 있는 폴더를 회차로 표시합니다.
- 로컬 회차와 파일은 숫자 순서로 정렬됩니다(1, 2, 10). JPG, JPEG, PNG, WebP, BMP, GIF를 읽습니다. 폴더를 이동하거나 이름을 바꾸면 새 경로로 다시 열어 주세요.

- 페이지를 표시하면 작품별 회차, 페이지, 읽기 방향, 한 장 보기 설정을 로컬 앱 데이터 폴더의 ComicViewer/reading-history.json에 저장합니다. 다음 실행 시 마지막 작품의 목록과 이미지를 사이트에서 다시 불러옵니다. 즐겨찾기나 **최근 읽은 작품**에서 다른 작품을 열어도 이어서 읽을 수 있습니다.

- 최신 회차가 위에 있는 목록을 역순으로 표시합니다. 번외편과 부별 회차도 원래 순서를 따릅니다.
- 기본 방향은 오른쪽에서 왼쪽입니다. 하단에서 방향을 바꿀 수 있습니다.
- 가로 이미지는 한 장으로 표시합니다. 페이지 짝이 어긋나면 **1장 보기**를 누르세요. 예를 들어 7·8장에서 7장만 표시하면 다음 화면은 8·9장입니다.
- 주소창의 별로 즐겨찾기를 추가하거나 삭제합니다. 목록은 시스템별 로컬 앱 데이터 폴더의 ComicViewer/favorites.json에 저장됩니다. Windows에서는 기존 1.0의 즐겨찾기를 그대로 읽습니다.
- **전체 다운로드**에서 저장 폴더를 선택하면 회차별로 이미지가 저장됩니다. 중단 후 같은 폴더를 선택하면 기존 파일은 건너뜁니다. 다운로드 권한이 있는 작품에만 사용하세요.

| 조작 | 기능 |
| --- | --- |
| ← / → 또는 화면 좌우 클릭 | 읽기 방향에 따라 이동 |
| Space / 휠 아래 | 다음 화면 |
| V | 현재 화면 한 장 또는 두 장으로 전환 |
| Tab | 회차 목록 표시 또는 숨기기 |
| F11 | 전체화면 전환 |
| Esc / 우클릭 | 전체화면 종료 |

## 빌드 및 확인

[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)를 설치한 후 프로젝트 루트에서 실행하세요.

```sh
dotnet run --project ComicViewer.csproj
```

그래픽 세션에서 아래 명령을 실행하면 실제 창을 열어 회차 역순 정렬, 즐겨찾기 저장, 페이지 배치, 전체화면과 키 입력 처리를 검사합니다. 테스트는 임시 즐겨찾기 파일과 모의 이미지를 사용합니다. 종료 코드 0은 성공입니다.

```sh
dotnet run --project ComicViewer.csproj -- --self-test
```

다섯 플랫폼의 자체 포함 배포 파일과 SHA256SUMS.txt를 dist 아래 버전별 폴더에 생성하려면 다음 명령을 사용하세요.

```sh
dotnet run --file tools/package.cs
```

사이트별 목록과 이미지 추출은 `Site.cs`에서 처리합니다. 사이트 구조가 바뀌거나 지원하지 않는 형식이면 회차 또는 이미지가 표시되지 않을 수 있습니다.
