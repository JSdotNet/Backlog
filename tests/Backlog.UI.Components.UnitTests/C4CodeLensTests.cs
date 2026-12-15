namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// <see cref="C4CodeLens"/>: which tabs the Code level offers for a lens and a detail,
/// what each draws, which of its types are stubs, which uses are arrows, and what each
/// type's badge counts.
/// <para>
/// The level is a small shop: two aggregates, <c>Order</c> and <c>Customer</c>, sharing
/// the value object <c>Money</c>; an <c>Order</c> that holds its lines, a status enum and
/// the customer who placed it; a value object no aggregate holds; and an application
/// and an infrastructure namespace beside them, with a nested and an internal type.
/// </para>
/// </summary>
public sealed class C4CodeLensTests
{
    private const string Order = "Shop.Orders.Order";
    private const string OrderLine = "Shop.Orders.OrderLine";
    private const string Status = "Shop.Orders.Status";
    private const string Customer = "Shop.Customers.Customer";
    private const string Address = "Shop.Customers.Address";
    private const string Money = "Shop.Kernel.Money";
    private const string Coupon = "Shop.Kernel.Coupon";
    private const string OrderService = "Shop.Application.OrderService";
    private const string Cache = "Shop.Application.OrderService.Cache";
    private const string Helper = "Shop.Application.Helper";
    private const string Handler = "Shop.Application.OrderHandler";
    private const string Clock = "Shop.Infrastructure.Clock";

    private static C4CodeType Type(string id, C4CodeRole role = C4CodeRole.None, bool isPublic = true, bool nested = false, bool isEnum = false)
    {
        var name = id[(id.LastIndexOf('.') + 1)..];
        var @namespace = nested ? id[..id.LastIndexOf('.', id.LastIndexOf('.') - 1)] : id[..id.LastIndexOf('.')];
        return new C4CodeType(id, name, "class", "«class»", [$"src/{name}.cs"], [$"+ {name}()"], [$"+ {name}()", "- _x : int"])
        {
            Namespace = @namespace,
            Role = role,
            IsPublic = isPublic,
            IsNested = nested,
            IsEnum = isEnum
        };
    }

    private static C4CodeUse Use(string from, string to, C4CodeUseKind kind = C4CodeUseKind.Holds) => new(from, to, kind);

    internal static readonly C4CodeLevel Shop = new(
        "Shop",
        ["src"],
        [
            Type(Order, C4CodeRole.Root),
            Type(OrderLine, C4CodeRole.Entity),
            Type(Status, isEnum: true),
            Type(Customer, C4CodeRole.Root),
            Type(Address, C4CodeRole.ValueObject),
            Type(Money, C4CodeRole.ValueObject),
            Type(Coupon, C4CodeRole.ValueObject),
            Type(OrderService),
            Type(Cache, isPublic: false, nested: true),
            Type(Helper, isPublic: false),
            Type(Handler),
            Type(Clock),
        ],
        [
            Use(Order, OrderLine),
            Use(Order, Status),
            Use(Order, Customer),
            Use(Order, Money),
            Use(Order, Clock, C4CodeUseKind.References),
            Use(OrderLine, Money),
            Use(Customer, Address),
            Use(Customer, Money),
            Use(OrderService, Order, C4CodeUseKind.References),
            Use(OrderService, Clock),
            Use(Cache, Order),
            Use(Handler, OrderService),
            Use(Helper, Clock, C4CodeUseKind.Inherits),
        ],
        []);

    private static C4CodeTab Tab(IReadOnlyList<C4CodeTab> tabs, string title) => Assert.Single(tabs, tab => tab.Title == title);

    private static IEnumerable<string> Full(C4CodeTab tab) => tab.Types.Where(type => !type.Stub).Select(type => type.Type.Id);

    private static IEnumerable<string> Stubs(C4CodeTab tab) => tab.Types.Where(type => type.Stub).Select(type => type.Type.Id);

    private static IReadOnlyList<string> Arrows(C4CodeTab tab) => [.. tab.Uses.Select(use => $"{use.From} -> {use.To}")];

    [Fact]
    public void A_level_whose_base_lists_name_a_marker_opens_on_the_domain_lens()
    {
        Assert.Equal(C4CodeLensKind.Domain, C4CodeLens.DefaultLens(Shop));
    }

    [Fact]
    public void A_level_with_no_marker_opens_on_the_application_lens_never_everything()
    {
        var plain = Shop with { Types = [.. Shop.Types.Select(type => type with { Role = C4CodeRole.None })] };

        Assert.Equal(C4CodeLensKind.Application, C4CodeLens.DefaultLens(plain));
    }

    [Fact]
    public void The_domain_lens_has_a_tab_per_root_then_shared_then_unowned()
    {
        var tabs = C4CodeLens.Tabs(Shop, C4CodeLensKind.Domain, C4CodeDetail.Public);

        Assert.Equal(["Order", "Customer", "Shared", "Unowned"], tabs.Select(tab => tab.Title));
        Assert.Equal(tabs.Count, tabs.Select(tab => tab.Id).Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>An aggregate is its root and what it holds, without crossing into
    /// another root, which it draws as a stub; a value object two aggregates hold is
    /// Shared's, and a stub in each.</summary>
    [Fact]
    public void A_root_tab_draws_what_the_root_holds_and_stubs_other_roots_and_shared_types()
    {
        var tabs = C4CodeLens.Tabs(Shop, C4CodeLensKind.Domain, C4CodeDetail.Public);

        var order = Tab(tabs, "Order");
        Assert.Equal([Order, OrderLine, Status], Full(order));
        Assert.Equal([Customer, Money], Stubs(order));

        var customer = Tab(tabs, "Customer");
        Assert.Equal([Customer, Address], Full(customer));
        Assert.Equal([Money], Stubs(customer));

        Assert.Equal([Money], Full(Tab(tabs, "Shared")));
        Assert.Equal([Coupon], Full(Tab(tabs, "Unowned")));
    }

    [Fact]
    public void Only_holds_and_inherits_are_arrows_and_none_ends_on_an_enum()
    {
        var order = Tab(C4CodeLens.Tabs(Shop, C4CodeLensKind.Domain, C4CodeDetail.Public), "Order");

        Assert.Equal(
            [$"{Order} -> {OrderLine}", $"{Order} -> {Customer}", $"{Order} -> {Money}", $"{OrderLine} -> {Money}"],
            Arrows(order));
    }

    /// <summary>The badge counts the distinct types a box names without an arrow to
    /// them in this tab, and lists their names for the tooltip.</summary>
    [Fact]
    public void A_use_not_drawn_is_counted_on_the_badge_with_the_names_it_stands_for()
    {
        var order = Tab(C4CodeLens.Tabs(Shop, C4CodeLensKind.Domain, C4CodeDetail.Public), "Order");

        Assert.Equal(["Status", "Clock"], order.Types.Single(type => type.Type.Id == Order).Referenced);
        Assert.All(order.Types.Where(type => type.Stub), stub => Assert.Empty(stub.Referenced));
    }

    [Fact]
    public void A_domain_without_shared_or_unowned_types_has_neither_tab()
    {
        var level = Shop with
        {
            Types = [.. Shop.Types.Where(type => type.Id is not (Coupon or Money))],
            Uses = [.. Shop.Uses.Where(use => use.To != Money)]
        };

        Assert.Equal(["Order", "Customer"], C4CodeLens.Tabs(level, C4CodeLensKind.Domain, C4CodeDetail.Public).Select(tab => tab.Title));
    }

    private static IEnumerable<string> Everywhere(IReadOnlyList<C4CodeTab> tabs) =>
        tabs.SelectMany(tab => tab.Types).Select(type => type.Type.Id);

    /// <summary>The application lens is what the domain lens is not: the public types
    /// declared in a namespace, a tab per namespace in namespace order, each titled
    /// with what its namespace adds to the one the component's namespaces share.</summary>
    [Fact]
    public void The_application_lens_has_a_tab_per_namespace()
    {
        var tabs = C4CodeLens.Tabs(Shop, C4CodeLensKind.Application, C4CodeDetail.Public);

        Assert.Equal(["ns:Shop.Application", "ns:Shop.Infrastructure"], tabs.Select(tab => tab.Id));
        Assert.Equal(["Application", "Infrastructure"], tabs.Select(tab => tab.Title));
        Assert.Equal(["Shop.Application", "Shop.Infrastructure"], tabs.Select(tab => tab.FullTitle));

        var application = tabs[0];
        Assert.Equal([OrderService, Handler], Full(application));
        Assert.Empty(Stubs(application));
        Assert.Equal([Clock], Full(tabs[1]));
    }

    /// <summary>Only a use inside the namespace is an arrow; a use of a type in another
    /// namespace, or of a domain type, is on the badge.</summary>
    [Fact]
    public void A_use_across_namespaces_is_counted_on_the_badge()
    {
        var application = C4CodeLens.Tabs(Shop, C4CodeLensKind.Application, C4CodeDetail.Public)[0];

        Assert.Equal([$"{Handler} -> {OrderService}"], Arrows(application));
        Assert.Equal(["Order", "Clock"], application.Types.Single(type => type.Type.Id == OrderService).Referenced);
    }

    /// <summary>A component of one namespace is titled by that namespace's last
    /// segment, never by nothing; the global namespace says so.</summary>
    [Fact]
    public void A_namespace_that_is_the_shared_one_is_titled_by_its_last_segment()
    {
        var level = new C4CodeLevel(
            "One",
            ["src"],
            [Type("Shop.Orders.Placing.Placer"), Type("Shop.Orders.Ledger"), new C4CodeType("Loose", "Loose", "class", "«class»", [], [], [])],
            [],
            []);

        var tabs = C4CodeLens.Tabs(level, C4CodeLensKind.Application, C4CodeDetail.Public);

        Assert.Equal(["ns:", "ns:Shop.Orders", "ns:Shop.Orders.Placing"], tabs.Select(tab => tab.Id));
        Assert.Equal(["global namespace", "Shop.Orders", "Shop.Orders.Placing"], tabs.Select(tab => tab.Title));

        var single = new C4CodeLevel("One", ["src"], [Type("Shop.Orders.Ledger")], [], []);
        Assert.Equal(["Orders"], C4CodeLens.Tabs(single, C4CodeLensKind.Application, C4CodeDetail.Public).Select(tab => tab.Title));

        var nested = new C4CodeLevel("One", ["src"], [Type("Shop.Orders.Ledger"), Type("Shop.Orders.Placing.Placer")], [], []);
        Assert.Equal(["Orders", "Orders.Placing"], C4CodeLens.Tabs(nested, C4CodeLensKind.Application, C4CodeDetail.Public).Select(tab => tab.Title));
    }

    [Theory]
    [InlineData(C4CodeDetail.Names)]
    [InlineData(C4CodeDetail.Public)]
    public void Private_and_nested_types_are_hidden_below_the_all_detail(C4CodeDetail detail)
    {
        var tabs = C4CodeLens.Tabs(Shop, C4CodeLensKind.Application, detail);

        Assert.DoesNotContain(Everywhere(tabs), id => id is Cache or Helper);
    }

    [Fact]
    public void The_all_detail_shows_private_and_nested_types_too()
    {
        var tabs = C4CodeLens.Tabs(Shop, C4CodeLensKind.Application, C4CodeDetail.All);

        Assert.Equal([OrderService, Cache, Helper, Handler], Full(tabs[0]));
        Assert.Equal(["Clock"], tabs[0].Types.Single(type => type.Type.Id == Helper).Referenced);
        Assert.Equal(["ns:Shop.Application", "ns:Shop.Infrastructure"], tabs.Select(tab => tab.Id));
    }

    /// <summary>Everything at All is the level as it was drawn before the lenses:
    /// every type, every use an arrow, no badge, no band.</summary>
    [Fact]
    public void Everything_at_the_all_detail_is_every_type_and_every_use()
    {
        var tab = Assert.Single(C4CodeLens.Tabs(Shop, C4CodeLensKind.Everything, C4CodeDetail.All));

        Assert.Equal(Shop.Types.Select(type => type.Id), Full(tab));
        Assert.Equal(Shop.Uses, tab.Uses);
        Assert.All(tab.Types, type => Assert.Empty(type.Referenced));
    }

    /// <summary>A badge counts only what the detail draws: a private type a public one
    /// names is on its badge at All, where the private type is drawn, and not below.</summary>
    [Theory]
    [InlineData(C4CodeDetail.Names, new[] { "Order" })]
    [InlineData(C4CodeDetail.Public, new[] { "Order" })]
    [InlineData(C4CodeDetail.All, new[] { "Order", "Helper" })]
    public void A_badge_counts_only_the_types_the_detail_draws(C4CodeDetail detail, string[] expected)
    {
        var level = Shop with { Uses = [.. Shop.Uses, Use(OrderService, Helper, C4CodeUseKind.References)] };

        var tab = C4CodeLens.Tabs(level, C4CodeLensKind.Application, detail)[0];

        Assert.Equal([.. expected, "Clock"], tab.Types.Single(type => type.Type.Id == OrderService).Referenced);
    }

    /// <summary>Two roots of one name are told apart by their namespace; a name only
    /// one root has stays bare.</summary>
    [Fact]
    public void Roots_that_share_a_name_are_titled_with_their_namespace()
    {
        const string SalesOrder = "Shop.Sales.Order";
        var level = Shop with { Types = [.. Shop.Types, Type(SalesOrder, C4CodeRole.Root)] };

        var tabs = C4CodeLens.Tabs(level, C4CodeLensKind.Domain, C4CodeDetail.Public);

        Assert.Equal(["Shop.Orders.Order", "Customer", "Shop.Sales.Order", "Shared", "Unowned"], tabs.Select(tab => tab.Title));
    }

    [Fact]
    public void A_level_with_no_types_has_no_tabs()
    {
        var empty = new C4CodeLevel("None", [], [], [], []);

        Assert.Empty(C4CodeLens.Tabs(empty, C4CodeLensKind.Domain, C4CodeDetail.Public));
        Assert.Empty(C4CodeLens.Tabs(empty, C4CodeLensKind.Application, C4CodeDetail.Public));
    }
}
