using System.Globalization;

namespace BatteryTray
{
    /// <summary>UI texts: Polish when Windows is in Polish, English otherwise.</summary>
    internal static class L
    {
        public static readonly bool Pl = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl";

        static string T(string en, string pl) => Pl ? pl : en;

        public static string Kind(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Mouse: return T("Mouse", "Mysz");
                case DeviceKind.Keyboard: return T("Keyboard", "Klawiatura");
                case DeviceKind.Headset: return T("Headset", "Słuchawki");
                case DeviceKind.Gamepad: return T("Controller", "Kontroler");
                default: return T("Device", "Urządzenie");
            }
        }

        public static string Charging => T("charging", "ładowanie");
        public static string Full => T("fully charged", "naładowane");
        public static string Asleep => T("asleep / off", "uśpione / wyłączone");
        public static string NotConnected => T("not connected", "niepodłączone");
        public static string ReadError => T("read error", "błąd odczytu");
        public static string At => T("at", "o");
        public static string NoDevices => T("No supported wireless devices found", "Nie znaleziono obsługiwanych urządzeń");
        public static string Searching => T("Looking for devices…", "Szukam urządzeń…");

        public static string MenuStyle => T("Display", "Wygląd");
        public static string StyleWidget => T("Widget on the taskbar", "Widżet na pasku zadań");
        public static string StyleTray => T("Separate tray icons", "Osobne ikony w zasobniku");
        public static string MenuRefresh => T("Refresh now", "Odśwież teraz");
        public static string MenuShow => T("Show on taskbar", "Pokaż na pasku zadań");
        public static string MenuAutostart => T("Start with Windows", "Uruchamiaj razem z Windows");
        public static string MenuLog => T("Open log folder", "Otwórz folder z logiem");
        public static string MenuAbout => T("Project page (GitHub)", "Strona projektu (GitHub)");
        public static string MenuExit => T("Exit", "Zamknij");

        public static string LowTitle => T("Low battery", "Niski poziom baterii");
        public static string LowText(string who, int level) =>
            Pl ? $"{who}: {level}%. Podłącz ładowanie." : $"{who}: {level}%. Plug in the charger.";
    }
}
