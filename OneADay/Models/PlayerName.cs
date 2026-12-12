using System.Text.Json.Serialization;

namespace OneADay.Models;

/// <summary>
/// A Twenty Four player: the random id their browser keeps, the number the server gave them, in
/// order, the first time they got a hand right, and the animal they chose, if they have (PRD 07).
/// Kept together, encrypted, in their browser; on the board with their name beside them.
/// </summary>
/// <param name="Animal">
/// The animal they chose, or null until they do. Every player gets one choice (author's decision,
/// 2026-12-11). Left out of the file when there's none, so a row from before choosing reads the same.
/// </param>
public sealed record TwentyFourPlayer(
    Guid Id,
    int Number,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Animal = null)
{
    /// <summary>
    /// The name they go by, such as "Otter 17". Saved with every board row, so the board file can
    /// be read by eye; worked out afresh each time, never read back.
    /// </summary>
    public string Name => PlayerName.For(Id, Number, Animal);

    /// <summary>Whether they've used their one choice of animal.</summary>
    [JsonIgnore]
    public bool HasChosen => Animal is not null;
}

/// <summary>
/// The name a Twenty Four player goes by on the scoreboard: an animal and their number, such as
/// "Otter 17" (PRD 07).
/// </summary>
/// <remarks>
/// <para>A player starts with an animal from their id, and may choose another from
/// <see cref="Animals"/>, once (author's decision, 2026-12-11). They pick from a list and never
/// type, so nothing a visitor types is ever shown to the others and the board never needs
/// moderating (author's decision, 2026-10-29).</para>
///
/// <para>No two players share a name, because no two share a number: the server gives them out in
/// order (author's decision, 2026-10-29), and a player's number never changes.</para>
/// </remarks>
public static class PlayerName
{
    /// <summary>
    /// The animals players start with, picked by their id. <b>Never edit this list</b>, not even
    /// its order: a player who hasn't chosen gets theirs from it, so a change would rename
    /// everyone who hasn't. It was the whole list until players could choose (2026-12-11).
    /// </summary>
    public static readonly string[] Given =
    [
        "Duck", "Otter", "Badger", "Heron", "Fox", "Owl", "Hare", "Wren",
        "Robin", "Finch", "Puffin", "Lynx", "Panda", "Koala", "Gecko", "Newt",
        "Llama", "Bison", "Crane", "Goose", "Swan", "Falcon", "Hedgehog", "Walrus",
        "Marmot", "Lemur", "Tapir", "Ibex", "Seal", "Moose", "Penguin", "Sparrow",
    ];

    /// <summary>
    /// Every animal a player can choose, in alphabetical order, the starting ones among them. Each
    /// is a plain animal with no second meaning on a public page: no insults, slang or slurs, so
    /// none of rat, pig, weasel, ape and the like, nor
    /// starfish or gerbil, which have crude ones (cold review, 2026-12-11).
    /// </summary>
    /// <remarks>
    /// Words can be added freely. A word taken off stops showing: a player who chose it goes back
    /// to the animal they started with, keeping their number, so a word found to be a poor choice
    /// can be taken off the board. They don't get another choice.
    /// </remarks>
    public static readonly string[] Animals =
    [
        "Albatross", "Alligator", "Alpaca", "Antelope", "Armadillo", "Axolotl",
        "Badger", "Bear", "Beetle", "Beluga", "Bison", "Bluebird", "Bobcat", "Bumblebee", "Butterfly",
        "Camel", "Canary", "Capybara", "Cardinal", "Caribou", "Chameleon", "Cheetah", "Chickadee",
        "Chinchilla", "Chipmunk", "Cobra", "Condor", "Crane", "Cricket", "Crocodile", "Curlew",
        "Deer", "Dingo", "Dolphin", "Dove", "Dragonfly", "Duck", "Dugong",
        "Eagle", "Egret", "Elephant", "Elk", "Emu",
        "Falcon", "Fennec", "Ferret", "Finch", "Firefly", "Flamingo", "Fox",
        "Gazelle", "Gecko", "Giraffe", "Goose", "Gull",
        "Hamster", "Hare", "Hawk", "Hedgehog", "Heron", "Hippo", "Hummingbird",
        "Ibex", "Ibis", "Iguana",
        "Jaguar", "Jay", "Jellyfish",
        "Kangaroo", "Kestrel", "Kingfisher", "Kiwi", "Koala", "Kookaburra",
        "Ladybug", "Lamb", "Lapwing", "Lark", "Lemur", "Leopard", "Lion", "Llama", "Lobster", "Lynx",
        "Macaw", "Magpie", "Mallard", "Manatee", "Mantis", "Marlin", "Marmot", "Marten", "Meerkat",
        "Mongoose", "Moose", "Moth",
        "Narwhal", "Newt", "Nightingale",
        "Ocelot", "Octopus", "Okapi", "Orca", "Oriole", "Osprey", "Ostrich", "Otter", "Owl",
        "Panda", "Pangolin", "Parrot", "Pelican", "Penguin", "Pheasant", "Platypus", "Plover", "Pony",
        "Porcupine", "Possum", "Pufferfish", "Puffin", "Puma", "Python",
        "Quail", "Quokka",
        "Rabbit", "Raven", "Reindeer", "Rhino", "Robin",
        "Salamander", "Salmon", "Sandpiper", "Seahorse", "Seal", "Serval", "Skylark", "Sloth", "Snail",
        "Sparrow", "Squid", "Squirrel", "Starling", "Stingray", "Stoat", "Stork", "Swan", "Swift",
        "Tapir", "Tern", "Tiger", "Tortoise", "Toucan", "Turtle",
        "Wallaby", "Walrus", "Warbler", "Whale", "Wolf", "Wombat", "Wren",
        "Yak",
        "Zebra",
    ];

    /// <summary>Whether a player can choose this animal: it's on the list, spelled as there.</summary>
    public static bool IsAnimal(string? animal) => animal is not null && Array.IndexOf(Animals, animal) >= 0;

    /// <summary>The animal a player starts with, from their id.</summary>
    public static string Starting(Guid player) =>
        // The id's first bytes are random. Its middle bytes hold its version and variant, the
        // same in every id, and would make every animal alike.
        Given[BitConverter.ToUInt32(player.ToByteArray(), 0) % (uint)Given.Length];

    /// <summary>
    /// A player's name: the animal they chose, while it's on the list, or else the one they
    /// started with, and their number.
    /// </summary>
    public static string For(Guid player, int number, string? chosen = null) =>
        $"{(IsAnimal(chosen) ? chosen : Starting(player))} {number}";
}
