using System.Globalization;
using Aitasks.Core;

namespace Aitasks.Panel;

/// <summary>All text shown to the user, in one language.</summary>
public abstract class Strings
{
    public static Strings For(LanguageChoice choice) => choice switch
    {
        LanguageChoice.English => new English(),
        LanguageChoice.Korean => new Korean(),
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko" ? new Korean() : new English(),
    };

    public abstract string NothingUnused { get; }
    public abstract string FiguresUnavailable { get; }
    public abstract string FiguresUnavailableHelp { get; }
    public abstract string NotRunning { get; }
    public abstract string Unknown { get; }
    public abstract string NoneRunning { get; }
    public abstract string UnusedGroup { get; }
    public abstract string RecentGroup(bool includesStarted);
    public abstract string RecentTip(bool includesStarted);
    public abstract string RoleName(ProcessRole role);
    public abstract string StartedPrograms { get; }
    public abstract string WebPages { get; }
    public abstract string WindowsAndPages { get; }
    public abstract string Extensions { get; }
    public abstract string TabNamesHint { get; }
    public abstract string NameReadAt(DateTimeOffset time);
    public abstract string NotTracked { get; }
    public abstract string NotTrackedTip { get; }
    public abstract string Committed { get; }
    public abstract string InRam { get; }
    public string Cpu => "CPU";
    public abstract string ProcessId { get; }
    public abstract string Folder { get; }
    public abstract string InUse { get; }
    public abstract string UnnamedSession { get; }
    public abstract string WorkbookNameUnknown { get; }
    public abstract string NoVisibleWindow { get; }
    public abstract string Hidden { get; }
    public abstract string ExcelTracking(ExcelSession session);
    public abstract string NamesUnavailable { get; }
    public abstract string CheckBeforeClosing { get; }
    public abstract string Applications { get; }
    public abstract string SearchApplications { get; }
    public abstract string NoMatches { get; }
    public abstract string Back { get; }
    public abstract string Options { get; }
    public abstract string Language { get; }
    public abstract string SameAsWindows { get; }
    public abstract string SettingsNotRead { get; }
    public abstract string SettingsNotSaved { get; }
    public abstract string Open { get; }
    public abstract string Exit { get; }

    public abstract string UnusedAmount(long bytes);
    public abstract string UnusedItems(int count);
    public abstract string CountingSince(DateTimeOffset time);
    public abstract string UnusedFor(TimeSpan time);
    public abstract string UnusedOf(long unused, long total);
    public abstract string RamAmounts(SystemMemory memory);
    public abstract string AppItself(string app);
    public abstract string Selected(int count);
    public abstract string Duration(TimeSpan time);

    public static string RamShare(SystemMemory m) =>
        "RAM " + (100.0 * m.UsedBytes / m.TotalBytes).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>1 MB is 1,048,576 bytes, as in Task Manager.</summary>
    public static string Bytes(long bytes)
    {
        var megabytes = bytes / 1048576.0;
        return megabytes >= 999.5
            ? (megabytes / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
            : megabytes.ToString("0", CultureInfo.InvariantCulture) + " MB";
    }

    public string Percent(double? share) => share switch
    {
        null => Unknown,
        > 0.0005 and < 0.01 => (share.Value * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%",
        _ => (share.Value * 100).ToString("0", CultureInfo.InvariantCulture) + "%",
    };

    private sealed class English : Strings
    {
        public override string NothingUnused => "Nothing unused";
        public override string FiguresUnavailable => "Figures unavailable";
        public override string FiguresUnavailableHelp => "Windows did not return the process list. Trying again.";
        public override string NotRunning => "Not running";
        public override string Unknown => "Unknown";
        public override string NoneRunning => "None of your applications are running";
        public override string UnusedGroup => "Unused for 1h or more";
        public override string RecentGroup(bool includesStarted) => includesStarted ? "Recent + started programs" : "Used within 1h";
        public override string RecentTip(bool includesStarted) =>
            "Used or first seen in the last hour. Each list opens largest first."
            + (includesStarted ? "\nIncludes programs this app started, regardless of activity." : "");
        public override string RoleName(ProcessRole role) => role switch
        {
            ProcessRole.Main => "Main process",
            ProcessRole.Server => "Server",
            ProcessRole.ServerHelper => "Server helper",
            ProcessRole.Renderer => "Web page",
            ProcessRole.Window => "Window or page",
            ProcessRole.Extension => "Extension",
            ProcessRole.Gpu => "GPU",
            ProcessRole.Network => "Network",
            ProcessRole.Audio => "Audio",
            ProcessRole.Storage => "Storage",
            ProcessRole.Utility => "Utility",
            ProcessRole.CrashHandler => "Crash handler",
            _ => Unknown,
        };
        public override string StartedPrograms => "Started programs";
        public override string WebPages => "Web pages";
        public override string WindowsAndPages => "Windows and pages";
        public override string Extensions => "Extensions";
        public override string TabNamesHint => "To see tab names here, press Shift+Esc in Chrome. Its Task Manager can stay minimized. Incognito tabs are never named.";
        public override string NameReadAt(DateTimeOffset time) => $"Name read at {time.LocalDateTime:HH:mm}";
        public override string NotTracked => "Not tracked";
        public override string NotTrackedTip => "Running applications you have not chosen, with all the memory they hold. Windows services are not listed.";
        public override string Committed => "Committed";
        public override string InRam => "In RAM";
        public override string ProcessId => "Process ID";
        public override string Folder => "Folder";
        public override string InUse => "In use";
        public override string UnnamedSession => "Unnamed session";
        public override string WorkbookNameUnknown => "Workbook name unknown";
        public override string NoVisibleWindow => "No visible window";
        public override string Hidden => "Hidden";
        public override string ExcelTracking(ExcelSession session)
        {
            var mode = session.Mode == ExcelMode.Edit ? "Edit" : "Read-only";
            var state = session.State switch
            {
                ExcelSessionState.Starting => "Starting Excel",
                ExcelSessionState.Opened => "Workbook opened",
                ExcelSessionState.Displayed => "Workbook shown",
                ExcelSessionState.Closed => "Tracked workbook closed",
                ExcelSessionState.OpenFailed => "Open failed",
                ExcelSessionState.Unconfirmed => "Close unconfirmed",
                _ => "Outcome unknown",
            };
            var end = session.EndedAtUtc is { } time ? $"\nTracking ended {time.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : "";
            return $"{session.Origin} · {mode} · {state}{end}";
        }
        public override string NamesUnavailable => "Some names are unavailable";
        public override string AppItself(string app) => $"{app} app";
        public override string CheckBeforeClosing => "Check for running or unsaved work first";
        public override string Applications => "Applications";
        public override string SearchApplications => "Search running applications";
        public override string NoMatches => "No running application matches.";
        public override string Back => "Back";
        public override string Options => "Applications and language";
        public override string Language => "Language";
        public override string SameAsWindows => "Same as Windows";
        public override string SettingsNotRead => "Your saved choices could not be read. They are kept, and changes apply until aitasks closes.";
        public override string SettingsNotSaved => "Your choices could not be saved. They apply until aitasks closes.";
        public override string Open => "Open aitasks";
        public override string Exit => "Exit";
        public override string UnusedAmount(long bytes) => $"{Bytes(bytes)} unused";
        public override string UnusedItems(int count) => (count == 1 ? "1 item" : $"{count} items") + " unused for over an hour";
        public override string CountingSince(DateTimeOffset time) => $"Counting since {time.LocalDateTime:HH:mm}";
        public override string UnusedFor(TimeSpan time) => $"Unused for {Duration(time)}";
        public override string UnusedOf(long unused, long total) => $"{Bytes(unused)} of {Bytes(total)} unused";
        public override string RamAmounts(SystemMemory m) => $"{Gigabytes(m.UsedBytes)} of {Gigabytes(m.TotalBytes)} GB";
        public override string Selected(int count) => $"{count} selected";
        public override string Duration(TimeSpan t) =>
            t.TotalDays >= 1 ? $"{(int)t.TotalDays}d {t.Hours}h" : t.TotalHours >= 1 ? $"{t.Hours}h {t.Minutes:00}m" : $"{t.Minutes}m";
    }

    private sealed class Korean : Strings
    {
        public override string NothingUnused => "미사용 항목 없음";
        public override string FiguresUnavailable => "수치를 읽을 수 없음";
        public override string FiguresUnavailableHelp => "Windows에서 프로세스 목록을 받지 못했습니다. 다시 시도합니다.";
        public override string NotRunning => "실행 중 아님";
        public override string Unknown => "알 수 없음";
        public override string NoneRunning => "선택한 앱이 실행 중이 아닙니다";
        public override string UnusedGroup => "1시간 이상 미사용";
        public override string RecentGroup(bool includesStarted) => includesStarted ? "최근 사용 + 실행한 프로그램" : "1시간 이내 사용";
        public override string RecentTip(bool includesStarted) =>
            "최근 1시간 안에 사용했거나 처음 감지한 항목입니다. 각 목록은 열 때 메모리 사용량이 큰 순서로 정렬됩니다."
            + (includesStarted ? "\n앱이 실행한 프로그램은 사용 여부와 관계없이 포함됩니다." : "");
        public override string RoleName(ProcessRole role) => role switch
        {
            ProcessRole.Main => "메인 프로세스",
            ProcessRole.Server => "서버",
            ProcessRole.ServerHelper => "서버 보조 프로세스",
            ProcessRole.Renderer => "웹페이지",
            ProcessRole.Window => "창 또는 페이지",
            ProcessRole.Extension => "확장 프로그램",
            ProcessRole.Gpu => "GPU",
            ProcessRole.Network => "네트워크",
            ProcessRole.Audio => "오디오",
            ProcessRole.Storage => "저장소",
            ProcessRole.Utility => "유틸리티",
            ProcessRole.CrashHandler => "오류 보고",
            _ => Unknown,
        };
        public override string StartedPrograms => "실행한 프로그램";
        public override string WebPages => "웹페이지";
        public override string WindowsAndPages => "창과 페이지";
        public override string Extensions => "확장 프로그램";
        public override string TabNamesHint => "Chrome에서 Shift+Esc를 누르면 여기에 탭 이름이 나옵니다. Chrome 작업 관리자는 최소화해 두어도 됩니다. 시크릿 탭 이름은 읽지 않습니다.";
        public override string NameReadAt(DateTimeOffset time) => $"{time.LocalDateTime:HH:mm}에 읽은 이름";
        public override string NotTracked => "추적하지 않는 앱";
        public override string NotTrackedTip => "실행 중이지만 선택하지 않은 앱과 각 앱의 전체 메모리입니다. Windows 서비스는 나오지 않습니다.";
        public override string Committed => "커밋됨";
        public override string InRam => "RAM";
        public override string ProcessId => "프로세스 ID";
        public override string Folder => "폴더";
        public override string InUse => "사용 중";
        public override string UnnamedSession => "이름 없는 세션";
        public override string WorkbookNameUnknown => "통합 문서 이름 알 수 없음";
        public override string NoVisibleWindow => "표시된 창 없음";
        public override string Hidden => "숨김";
        public override string ExcelTracking(ExcelSession session)
        {
            var mode = session.Mode == ExcelMode.Edit ? "편집" : "읽기 전용";
            var state = session.State switch
            {
                ExcelSessionState.Starting => "Excel 시작 중",
                ExcelSessionState.Opened => "통합 문서 열림",
                ExcelSessionState.Displayed => "통합 문서 표시됨",
                ExcelSessionState.Closed => "추적한 통합 문서 닫힘",
                ExcelSessionState.OpenFailed => "열기 실패",
                ExcelSessionState.Unconfirmed => "닫힘 여부 미확인",
                _ => "결과 알 수 없음",
            };
            var end = session.EndedAtUtc is { } time ? $"\n추적 종료 {time.ToLocalTime():yyyy-MM-dd HH:mm:ss}" : "";
            return $"{session.Origin} · {mode} · {state}{end}";
        }
        public override string NamesUnavailable => "일부 이름을 읽을 수 없음";
        public override string AppItself(string app) => $"{app} 앱";
        public override string CheckBeforeClosing => "닫기 전에 작업과 저장 여부를 확인하세요";
        public override string Applications => "앱";
        public override string SearchApplications => "실행 중인 앱 검색";
        public override string NoMatches => "일치하는 앱이 없습니다.";
        public override string Back => "뒤로";
        public override string Options => "앱 및 언어 설정";
        public override string Language => "언어";
        public override string SameAsWindows => "Windows와 동일";
        public override string SettingsNotRead => "저장된 설정을 읽지 못했습니다. 기존 설정은 그대로 두며, 변경 내용은 aitasks를 종료하기 전까지만 적용됩니다.";
        public override string SettingsNotSaved => "설정을 저장하지 못했습니다. aitasks를 종료하기 전까지만 적용됩니다.";
        public override string Open => "aitasks 열기";
        public override string Exit => "종료";
        public override string UnusedAmount(long bytes) => $"미사용 {Bytes(bytes)}";
        public override string UnusedItems(int count) => $"{count}개 항목이 1시간 넘게 미사용";
        public override string CountingSince(DateTimeOffset time) => $"{time.LocalDateTime:HH:mm}부터 측정";
        public override string UnusedFor(TimeSpan time) => $"{Duration(time)} 동안 미사용";
        public override string UnusedOf(long unused, long total) => $"{Bytes(total)} 중 {Bytes(unused)} 미사용";
        public override string RamAmounts(SystemMemory m) => $"{Gigabytes(m.TotalBytes)} GB 중 {Gigabytes(m.UsedBytes)} GB 사용";
        public override string Selected(int count) => $"{count}개 선택";
        public override string Duration(TimeSpan t) =>
            t.TotalDays >= 1 ? $"{(int)t.TotalDays}일 {t.Hours}시간" : t.TotalHours >= 1 ? $"{t.Hours}시간 {t.Minutes}분" : $"{t.Minutes}분";
    }

    private static string Gigabytes(long bytes) => (bytes / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture);
}
