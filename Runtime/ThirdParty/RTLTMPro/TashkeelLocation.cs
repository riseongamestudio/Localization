namespace RTLTMPro
{
    internal struct TashkeelLocation
    {
        internal char Tashkeel { get; set; }
        internal int Position { get; set; }

        internal TashkeelLocation(TashkeelCharacters tashkeel, int position) : this()
        {
            Tashkeel = (char) tashkeel;
            Position = position;
        }
    }
}