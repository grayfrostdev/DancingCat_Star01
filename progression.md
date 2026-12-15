# 프로젝트 작업 진행 상황 (Progression)

## 현재 작업: OBS 브라우저 소스 연동 (맵가리개 기능)
- [x] 로컬 HTTP + SSE 오버레이 서버 구현: [ObsOverlayServer.cs](file:///d:/projects/DancingCat/DancingCat/ObsOverlayServer.cs) (`http://localhost:18282/`, 투명 배경 HTML + 실시간 프레임/회전 동기화 + PNG 제공)
- [x] 설정 저장 및 메인 창 연동: [AppSettings.cs](file:///d:/projects/DancingCat/DancingCat/AppSettings.cs), [MainWindow.xaml.cs](file:///d:/projects/DancingCat/DancingCat/MainWindow.xaml.cs) (`EnableObsOverlay`, `HideDesktopCat` 추가 및 상태 브로드캐스트)
- [x] 설정 창 UI 추가: [SettingsWindow.xaml](file:///d:/projects/DancingCat/DancingCat/SettingsWindow.xaml), [SettingsWindow.xaml.cs](file:///d:/projects/DancingCat/DancingCat/SettingsWindow.xaml.cs) (`OBS 브라우저 소스 켜기`, URL 표시/복사, `내 화면에서 고양이 숨기기`)
- [x] 빌드 검증 완료 (경고 0개, 오류 0개 — 기존 실행 중인 `DancingCat.exe` 종료 후 재빌드/실행 필요)

## 이전 작업: 설정 창 크기 늘리기
- [x] [SettingsWindow.xaml](file:///d:/projects/DancingCat/DancingCat/SettingsWindow.xaml) 창 높이(Height)를 580에서 640으로 증가
- [x] 변경 사항 빌드 완료
