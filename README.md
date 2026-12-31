# ComicViewer

Windows에서 웹 만화를 두 장씩 읽는 WPF 뷰어입니다. 지원하는 사이트의 작품 목록 주소를 입력하고 **목록 열기**를 누른 뒤 왼쪽에서 회차를 선택하세요.

## 읽기

- 최신 회차가 위에 있는 목록을 역순으로 표시합니다. 번외편과 부별 회차도 원래 순서를 따릅니다.
- 기본 방향은 오른쪽에서 왼쪽입니다. 하단에서 방향을 바꿀 수 있습니다.
- 가로 이미지는 한 장으로 표시합니다. 페이지 짝이 어긋나면 **1장 보기**를 누르세요. 예를 들어 7·8장에서 7장만 표시하면 다음 화면은 8·9장입니다.
- 주소창의 별로 즐겨찾기를 추가하거나 삭제합니다. 목록은 `%LOCALAPPDATA%\ComicViewer\favorites.json`에 저장됩니다.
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

Windows와 .NET 7 SDK가 필요합니다. 빌드 결과물을 다른 PC로 옮길 때는 dist 폴더 전체를 복사하고 .NET 7 Desktop Runtime을 설치하세요.

```powershell
dotnet publish -c Release -o dist
.\dist\ComicViewer.exe
```

아래 테스트는 외부 사이트에 접속하지 않습니다. 마지막 테스트는 실제 창을 잠시 열어 키보드 입력을 확인합니다.

```powershell
dotnet dist/ComicViewer.dll --test-layout
dotnet dist/ComicViewer.dll --test-favorites
dotnet dist/ComicViewer.dll --test-focus
```

사이트별 목록과 이미지 추출은 `Site.cs`에서 처리합니다. 사이트 구조가 바뀌거나 지원하지 않는 형식이면 회차 또는 이미지가 표시되지 않을 수 있습니다.
