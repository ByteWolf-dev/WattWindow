using Web.Validation;

namespace TestProject.Validation;

public class CleanNameAttributeTests
{
    [Theory]
    [InlineData("fuck")]
    [InlineData("Fuck this dishwasher")]
    [InlineData("F.U.C.K")]
    [InlineData("f u c k")]
    [InlineData("fuuuuuck")]
    [InlineData("phuck_fvck_FUCKER")]
    [InlineData("5h1t plug")]
    [InlineData("big_dick")]
    [InlineData("Shiiit")]
    [InlineData("n1gg3r")]
    [InlineData("Heil Hitler")]
    [InlineData("H1tl3r fridge")]
    [InlineData("Hurensohn")]
    [InlineData("Scheiße")]
    [InlineData("Arsch")]
    [InlineData("du Wichser")]
    [InlineData("Fötze")]
    [InlineData("ass")]
    [InlineData("A$$")]
    [InlineData("merde")]
    [InlineData("cazzo")]
    [InlineData("kurwa")]
    [InlineData("сука")]
    [InlineData("puta madre")]
    [InlineData("orospu")]
    [InlineData("klootzak")]
    public void Rejects_offensive_names_and_their_disguises(string name)
    {
        Assert.True(CleanNameAttribute.IsOffensive(name), name);
    }

    [Theory]
    [InlineData("Dishwasher")]
    [InlineData("Classic oven")]
    [InlineData("Glass holder")]
    [InlineData("Cocktail fridge")]
    [InlineData("Basement pump")]
    [InlineData("Therapist office heater")]
    [InlineData("Crisis generator")]
    [InlineData("Kitchen kettle")]
    [InlineData("Assistant charger")]
    [InlineData("Titan pump")]
    [InlineData("Analog clock")]
    [InlineData("Spaßbad Pumpe")]
    [InlineData("Wäschetrockner")]
    [InlineData("Steckdose Waschküche links neben dem Wäschetrockner")]
    [InlineData("Kühlgefrierkombinationseinbaugerät (Keller)")]
    [InlineData("Plug 1")]
    [InlineData("Heizung 2. Stock")]
    [InlineData("demo")]
    [InlineData("Kaffeemaschine")]
    [InlineData("Dreckwasserpumpe")]
    [InlineData("Seifenblasen Maschine")]
    [InlineData("Wasserhahn Heizung")]
    [InlineData("Coffee maker")]
    [InlineData("Wallbox")]
    [InlineData("E-Auto Ladegerät")]
    [InlineData("Poolpumpe")]
    [InlineData("Gaming PC")]
    [InlineData("Hot tub")]
    public void Accepts_ordinary_names(string name)
    {
        Assert.False(CleanNameAttribute.IsOffensive(name), name);
    }
}
