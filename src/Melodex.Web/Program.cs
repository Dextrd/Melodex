using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Melodex.Client;
using Melodex.Web;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.Logging.AddProvider(new ErrorReporter());

// The web app is just another client of the public API, served from the same origin.
builder.Services.AddScoped<AuthState>();
builder.Services.AddScoped<Theme>();
// A page's reads end when it's left (#371): see PageScope. Services that outlive pages ask through the lasting client.
builder.Services.AddScoped<PageScope>();
// A GET already on its way is shared by whoever else asks for it at the time (#374), across both clients.
builder.Services.AddScoped<InFlight>();
builder.Services.AddScoped(services => new HttpClient(new PageRequests(services.GetRequiredService<Microsoft.JSInterop.IJSRuntime>(),
    new SignInHandler(services.GetRequiredService<AuthState>(), new SharedGets(services.GetRequiredService<InFlight>()))))
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
});
builder.Services.AddScoped<MelodexClient>();
builder.Services.AddKeyedScoped(PageScope.LastingKey, (services, _) => new MelodexClient(
    new HttpClient(new SignInHandler(services.GetRequiredService<AuthState>(), new SharedGets(services.GetRequiredService<InFlight>())))
    {
        BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
    }));
builder.Services.AddScoped<Preferences>();
builder.Services.AddScoped<ServerEvents>();
builder.Services.AddScoped<Notices>();
builder.Services.AddScoped<TaskNotices>();
builder.Services.AddScoped<RequestTracker>();
builder.Services.AddScoped<WishlistStore>();
builder.Services.AddScoped<MarkStore>();
builder.Services.AddScoped<Schedules>();
builder.Services.AddScoped<Player>();
builder.Services.AddScoped<LibraryStore>();
builder.Services.AddScoped<SearchMemory>();
builder.Services.AddScoped<PageCache>();
builder.Services.AddScoped<ToolsMemory>();
builder.Services.AddScoped<Glimpses>();
builder.Services.AddScoped<NavSections>();
builder.Services.AddScoped<ViewTransitions>();

var host = builder.Build();
ErrorReporter.Js = host.Services.GetRequiredService<Microsoft.JSInterop.IJSRuntime>() as Microsoft.JSInterop.IJSInProcessRuntime;
await host.RunAsync();
