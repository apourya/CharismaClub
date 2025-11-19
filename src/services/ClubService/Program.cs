var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
app.UseMiddleware<Charisma.Common.ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();

// In-memory club store
var clubs = new List<Club> {
    new Club { Id = 1, Name = "Chess Club", Description = "A club for chess enthusiasts." },
    new Club { Id = 2, Name = "Book Club", Description = "Discuss and share your favorite books." },
    new Club { Id = 3, Name = "Fitness Club", Description = "Stay fit and healthy together." }
};

// In-memory club members
var clubMembers = new Dictionary<int, List<Member>> {
    { 1, new List<Member> {
        new Member(1, "John", "Doe", "john@example.com"),
        new Member(2, "Jane", "Smith", "jane@example.com")
    }},
    { 2, new List<Member> {
        new Member(3, "Alice", "Brown", "alice@example.com")
    }},
    { 3, new List<Member>() }
};

app.MapGet("/api/clubs", () => clubs);

app.MapGet("/api/clubs/{id:int}", (int id) =>
{
    var club = clubs.FirstOrDefault(c => c.Id == id);
    return club is not null ? Results.Ok(club) : Results.NotFound();
});

app.MapPost("/api/clubs", (ClubCreateDto dto) =>
{
    var newId = clubs.Count > 0 ? clubs.Max(c => c.Id) + 1 : 1;
    var club = new Club { Id = newId, Name = dto.Name, Description = dto.Description };
    clubs.Add(club);
    return Results.Created($"/api/clubs/{club.Id}", club);
});

app.MapGet("/api/clubs/{id:int}/members", (int id) =>
{
    if (!clubMembers.ContainsKey(id)) return Results.NotFound();
    return Results.Ok(clubMembers[id]);
});

app.MapGet("/api/clubs/{id:int}/leaderboard", (int id) =>
{
    // Simulated leaderboard data
    var leaderboard = new[] {
        new { rank = 1, name = "John Doe", points = 1200 },
        new { rank = 2, name = "Jane Smith", points = 950 },
        new { rank = 3, name = "Alice Brown", points = 800 }
    };
    return Results.Ok(leaderboard);
});

app.MapGet("/api/clubs/{id:int}/metrics", (int id) =>
{
    // Simulated metrics data
    var metrics = new {
        totalMembers = clubMembers.ContainsKey(id) ? clubMembers[id].Count : 0,
        totalPoints = 5000,
        rewardsRedeemed = 12
    };
    return Results.Ok(metrics);
});

app.MapPost("/api/clubs/{id:int}/invite", (int id, InviteDto invite) =>
{
    if (!clubMembers.ContainsKey(id)) return Results.NotFound();
    var newId = clubMembers.SelectMany(x => x.Value).Count() + 1;
    clubMembers[id].Add(new Member(newId, "Invited", "User", invite.Email));
    return Results.Ok();
});

app.Run();

record Club(int Id, string Name, string Description);
record ClubCreateDto(string Name, string Description);
record Member(int Id, string FirstName, string LastName, string Email);
record InviteDto(string Email);
