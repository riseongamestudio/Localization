namespace RTLTMPro
{
    internal struct TashkeelLocation
    {
        internal int Tashkeel { get; set; }
        internal int Position { get; set; }

        internal TashkeelLocation(TashkeelCharacters tashkeel, int position) : this()
        {
            Tashkeel = (int) tashkeel;
            Position = position;
        }
    }
}