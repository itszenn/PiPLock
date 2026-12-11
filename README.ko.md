# PiP Lock (Windows)

[English](README.md) | 한국어

Chrome와 Microsoft Edge의 별도 Picture-in-Picture(PiP) 창을 찾아 **위치·크기를 주기적으로 되돌리고**, 가능한 경우 **클릭 통과**를 적용하는 작고 독립적인 트레이 앱입니다. 브라우저에 확장 프로그램을 설치하거나 브라우저 프로세스에 코드를 주입하지 않습니다.

## 제안된 기본 사용 방식

- `Ctrl` + `Alt` + `L`: 감지된 PiP 창 잠금/해제. 잠긴 창이 있으면 우선 해제합니다.
- 트레이 아이콘을 더블클릭: 같은 동작.
- 트레이 메뉴 → **Choose detected PiP**: PiP 창이 여러 개일 때 정확한 대상을 선택.
- 트레이 메뉴 → **PiP opacity**: 10~100%를 10% 단위로 선택합니다. 잠긴 창에는 즉시 적용되며, 잠금이 없으면 다음 잠금부터 적용됩니다. 선택값은 다음 프로그램 실행에도 유지됩니다. 잠금 해제 시 원래 표시 상태로 복원합니다.
- 트레이 메뉴 → **Start with Windows**: 체크하면 다음 로그인부터 현재 실행 파일을 자동 시작합니다. 다시 클릭하면 해제됩니다. 관리자 권한은 필요하지 않으며, 실행 파일을 이동하면 새 위치에서 옵션을 다시 활성화해야 합니다. 앱이 시작된다고 PiP가 자동으로 잠기는 것은 아닙니다.
- 트레이 메뉴 → **Exit (restore window)**: 클릭 통과에 사용한 확장 창 스타일을 잠금 전 값으로 복원하고 종료.

앱의 기본 UI는 창을 띄우지 않는 트레이 아이콘입니다. 단축키 충돌 시 트레이 메뉴로도 이용할 수 있습니다.

## 동작 원리와 범위

1. 최상위 창을 열거하고 프로세스 이름이 `chrome` 또는 `msedge`인 창 중 제목이 `Picture-in-Picture`, `Picture in Picture`, `PiP`인 창을 후보로 봅니다.
2. 잠글 때 현재 사각형을 저장하고 125ms마다 `SetWindowPos`로 그 위치와 크기를 재적용합니다.
3. `WS_EX_LAYERED`와 `WS_EX_TRANSPARENT`를 함께 적용하여 기본 마우스 입력을 뒤쪽 창으로 통과시키고, 창 자체의 입력도 비활성화합니다. 해제·종료 시 변경한 스타일과 입력 허용 상태를 복구합니다.

## 중요한 한계 (확인 필요)

- 이것은 **브라우저의 비공개 창 구현을 제어하는 방식이 아니라**, 공개 Win32 창 속성을 바꾸는 보조 도구입니다. Chrome/Edge 업데이트, Windows 버전, PiP 방식(일반 video PiP / Document PiP), 표시 언어에 따라 제목이나 창 구조가 바뀌면 감지되지 않을 수 있습니다.
- Microsoft가 문서화한 layered window의 클릭 통과와 창 입력 비활성화를 함께 적용합니다. 다만 Chromium의 렌더링 방식에 따라 영상 표시 문제가 발생할 수 있으며 실제 Chrome/Edge에서 확인해야 합니다. [Win32 Layered Windows](https://learn.microsoft.com/windows/win32/winmsg/window-features)
- 불투명도는 안전하게 원상 복구할 수 있는 창에만 적용합니다. 기존 레이어 속성을 읽을 수 없는 창은 변경하지 않습니다.
- “잠금”은 창의 이동·리사이즈를 OS 수준에서 막는 것이 아니라 저장한 좌표로 빠르게 되돌립니다. 아주 짧게 드래그되는 모습이 보일 수 있습니다.
- 앱이 강제 종료되면 창 스타일 복구 루틴이 실행되지 않습니다. 이때 PiP를 닫았다가 다시 열면 새 창에는 영향이 없고, 앱을 다시 실행하여 같은 창을 잠금/해제하거나 브라우저를 재시작하면 해제할 수 있습니다.
- 관리자 권한으로 실행된 브라우저 창은 권한 수준이 낮은 앱에서 제어가 제한될 수 있습니다. 이 경우 앱도 같은 권한으로 실행해야 할 수 있습니다.

Chrome와 Edge는 PiP를 부동 창으로 제공하며, Edge도 PiP 기능을 문서화합니다. 전역 단축키는 Win32 `RegisterHotKey`를 사용하므로 이미 다른 앱이 점유한 키 조합은 등록할 수 없습니다. 참고: [Microsoft Edge PiP](https://www.microsoft.com/en-us/edge/features/picture-in-picture), [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey), [SetWindowLongPtr](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowlongptra).

## 다운로드

[Releases](../../releases) 페이지에서 `PiPLock.exe`를 받아 실행합니다. 자체 포함 빌드이므로 .NET 설치가 필요 없습니다. 서명되지 않은 앱이라 SmartScreen 경고가 나올 수 있습니다(**추가 정보 → 실행**).

## 빌드

이 프로젝트는 .NET 8 SDK 이상과 Windows가 필요합니다. 실제 Chrome/Edge 입력 차단 여부는 수동 테스트가 필요합니다.

1. [.NET SDK](https://dotnet.microsoft.com/download/dotnet/8.0)를 설치합니다.
2. PowerShell에서 이 폴더로 이동합니다.
3. 다음을 실행합니다 (결과물은 단일 `PiPLock.exe`).

```powershell
dotnet publish .\PiPLock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\publish
```

4. `publish\PiPLock.exe`를 실행한 뒤, Chrome 또는 Edge에서 PiP를 연 상태로 `Ctrl+Alt+L`을 누릅니다.

## 수동 확인 시나리오

1. Chrome과 Edge 각각에서 지원 동영상 PiP를 연다.
2. 앱이 창을 감지하는지 트레이의 **Choose detected PiP** 메뉴에서 확인한다.
3. 잠근 뒤 창을 드래그·리사이즈해 원래 위치/크기로 돌아오는지 확인한다.
4. PiP 위를 클릭해 클릭 통과가 해당 PC에서 동작하는지 확인한다.
5. `Ctrl+Alt+L` 및 트레이의 종료 메뉴로 해제한 뒤, 일반 조작이 돌아오는지 확인한다.


## 면책 조항

PiP Lock은 독립 프로젝트이며 Google 또는 Microsoft와 관련이 없습니다. Chrome은 Google LLC의, Microsoft Edge와 Windows는 Microsoft Corporation의 상표이며 호환성 설명을 위해서만 언급합니다.

## 라이선스

[MIT](LICENSE)
