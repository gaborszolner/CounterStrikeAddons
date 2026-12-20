namespace AdminMenu
{
    public class AdminMenuConfig
    {
        public bool AutoTeamShuffleOnRoundStart { get; set; } = true;
        public int AutoTeamShuffleMinDifferentPercentage { get; set; } = 25;
        public string WelcomeMessage { get; set; } = "Welcome to the server {0}!";
        public int DateRangeForStatisticsInMonth { get; set; } = 3;
        public int MinimumPlayerCountToStatistic { get; set; } = 4;
        public bool AllowSameName { get; set; } = false;
        public int MuteAfterDeathInSecounds { get; set; } = 0;
        public string Language { get; set; } = "en";
        public AdminLevelsConfig AdminLevels { get; set; } = new();
    }

    // Minimum admin level required to see a menu option and use the related chat command.
    public class AdminLevelsConfig
    {
        public int Ban { get; set; } = 2;
        public int UnBan { get; set; } = 2;
        public int Kick { get; set; } = 2;
        public int Kill { get; set; } = 2;
        public int Slap { get; set; } = 2;
        public int DropWeapon { get; set; } = 2;
        public int SetTeam { get; set; } = 2;
        public int Rename { get; set; } = 2;
        public int Mute { get; set; } = 2;
        public int UnMute { get; set; } = 2;
        public int ChangeMap { get; set; } = 2;
        public int WeaponRestrict { get; set; } = 3;
        public int Respawn { get; set; } = 3;
        public int SetAdmin { get; set; } = 3;
        public int SetHP { get; set; } = 2;
        public int SetMoney { get; set; } = 2;
        public int SetRoundTime { get; set; } = 2;
        public int SetBuyTime { get; set; } = 2;
        public int TeamShuffle { get; set; } = 3;
        public int MapHandler { get; set; } = 3;
        public int BotHandler { get; set; } = 1;
    }
}
