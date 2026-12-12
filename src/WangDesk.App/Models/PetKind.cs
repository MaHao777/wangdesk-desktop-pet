namespace WangDesk.App.Models;

// Persisted numeric IDs. Only the first six have embedded tray frames.
public enum PetKind
{
    Teddy, Shiba, Beagle, Tabby, Calico, Siamese,
    Corgi, Golden, Husky, Samoyed, British, Tuxedo, BlackCat, Ragdoll,
    Rabbit, Fox, Hamster, Panda
}

public enum Species { Dog, Cat, Rabbit, Fox, Hamster, Panda }
public enum Ears { Fluffy, Pointed, Floppy, Round, Long, Folded }
public enum TailStyle { Puff, Curl, Tipped, Long, Short, Bushy }
public enum Coat { Plain, Saddle, Calico, Stripes, Mask, Spots, Blaze }
public enum Build { Standard, Round, Short, Slim }
public enum Eyes { Bright, Dot, Happy, Sleepy }
public enum Accessory { Collar, None, Scarf, Bow, Bell, Hat }
public enum Gait { Run, Walk, Hop }

public sealed record PetLook(Species Species, int Fur, int Shade, Ears Ears, TailStyle Tail,
    Coat Coat = Coat.Plain, Build Body = Build.Standard, Eyes Eyes = Eyes.Bright,
    Accessory Accessory = Accessory.Collar, int Accent = 0xFA5260, Gait Gait = Gait.Run)
{
    public bool Valid() => Enum.IsDefined(Species) && Enum.IsDefined(Ears) && Enum.IsDefined(Tail)
        && Enum.IsDefined(Coat) && Enum.IsDefined(Body) && Enum.IsDefined(Eyes)
        && Enum.IsDefined(Accessory) && Enum.IsDefined(Gait)
        && (uint)Fur <= 0xffffff && (uint)Shade <= 0xffffff && (uint)Accent <= 0xffffff;
}

public sealed record PetProfile(string Name, PetLook Look)
{
    public bool Valid() => !string.IsNullOrWhiteSpace(Name) && Name.Length <= 16
        && !Name.Any(char.IsControl) && Look is not null && Look.Valid();

    public static readonly PetProfile[] Catalog =
    [
        new("泰迪", new(Species.Dog, 0xF4A55D, 0xA55430, Ears.Fluffy, TailStyle.Puff)),
        new("柴犬", new(Species.Dog, 0xF4A55D, 0xD56A30, Ears.Pointed, TailStyle.Curl)),
        new("比格犬", new(Species.Dog, 0xFFF3DB, 0xA55430, Ears.Floppy, TailStyle.Tipped, Coat.Saddle, Accent: 0x28BBAA)),
        new("橘猫", new(Species.Cat, 0xFFBA53, 0xD56A30, Ears.Pointed, TailStyle.Long, Coat.Stripes)),
        new("三花猫", new(Species.Cat, 0xFFF3DB, 0x64596E, Ears.Pointed, TailStyle.Long, Coat.Calico, Accent: 0x28BBAA)),
        new("暹罗猫", new(Species.Cat, 0xDEBBA0, 0x64596E, Ears.Pointed, TailStyle.Long, Coat.Mask)),
        new("柯基", new(Species.Dog, 0xEB9245, 0xFFF3DB, Ears.Pointed, TailStyle.Short, Coat.Blaze, Build.Short)),
        new("金毛", new(Species.Dog, 0xFFC965, 0xC57835, Ears.Floppy, TailStyle.Bushy, Accessory: Accessory.Bell)),
        new("哈士奇", new(Species.Dog, 0xE4EAF6, 0x505B75, Ears.Pointed, TailStyle.Bushy, Coat.Mask, Accent: 0x4FAAFF)),
        new("萨摩耶", new(Species.Dog, 0xFFFDF4, 0xBACAE2, Ears.Pointed, TailStyle.Puff, Body: Build.Round, Eyes: Eyes.Happy)),
        new("英短", new(Species.Cat, 0xA4B4D1, 0x566580, Ears.Folded, TailStyle.Long, Body: Build.Round, Accessory: Accessory.Bell)),
        new("奶牛猫", new(Species.Cat, 0xFFFDF7, 0x393747, Ears.Pointed, TailStyle.Long, Coat.Spots)),
        new("黑猫", new(Species.Cat, 0x434156, 0x302E42, Ears.Pointed, TailStyle.Long, Body: Build.Slim, Accent: 0xFFBD44)),
        new("布偶猫", new(Species.Cat, 0xFFF5EA, 0x9D8075, Ears.Pointed, TailStyle.Bushy, Coat.Blaze, Accessory: Accessory.Bow, Accent: 0x53BFFF)),
        new("兔子", new(Species.Rabbit, 0xFFF4FA, 0xF9A4BB, Ears.Long, TailStyle.Short, Body: Build.Short, Gait: Gait.Hop)),
        new("狐狸", new(Species.Fox, 0xF07C38, 0x943B31, Ears.Pointed, TailStyle.Bushy, Body: Build.Slim, Accessory: Accessory.Scarf, Accent: 0x31BBAC)),
        new("仓鼠", new(Species.Hamster, 0xFFCF8D, 0xAD693A, Ears.Round, TailStyle.Short, Coat.Blaze, Build.Round, Eyes.Dot, Accessory.None, Gait: Gait.Walk)),
        new("熊猫", new(Species.Panda, 0xFFFDF5, 0x373647, Ears.Round, TailStyle.Short, Coat.Mask, Build.Round, Gait: Gait.Walk))
    ];
}
