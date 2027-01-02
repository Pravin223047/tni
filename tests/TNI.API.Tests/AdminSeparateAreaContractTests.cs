namespace TNI.API.Tests;

/// <summary>Guards the separate Admin application area: own layout/header/
/// sidebar, one page file per route, employee layout untouched by admin pages.</summary>
public sealed class AdminSeparateAreaContractTests
{
    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TNI.Intelligence.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        // Normalize line endings: the repo blobs are LF, but a Windows
        // checkout (core.autocrlf) materializes CRLF, so multi-line
        // contract needles containing "\n" would never match the raw
        // text there (Contains fails, DoesNotContain silently stops
        // guarding). Contract assertions must not depend on checkout
        // line endings.
        return File.ReadAllText(Path.Combine([dir!.FullName, .. parts]))
            .Replace("\r\n", "\n");
    }

    [Theory]
    [InlineData("AdminDashboard.razor", "/admin")]
    [InlineData("AdminUsers.razor", "/admin/users")]
    [InlineData("AdminHr.razor", "/admin/hr")]
    [InlineData("AdminClaims.razor", "/admin/claims")]
    [InlineData("AdminDocuments.razor", "/admin/documents")]
    [InlineData("AdminNotifications.razor", "/admin/notifications")]
    [InlineData("AdminBranding.razor", "/admin/branding")]
    [InlineData("AdminPolicy.razor", "/admin/policy")]
    [InlineData("AdminAudit.razor", "/admin/audit")]
    [InlineData("AdminHealth.razor", "/admin/health")]
    [InlineData("AdminReports.razor", "/admin/reports")]
    [InlineData("AdminSettings.razor", "/admin/settings")]
    [InlineData("IdentityUsers.razor", "/admin/identity/users")]
    public void AdminPage_UsesSeparateAdminLayout(string file, string route)
    {
        var page = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", file);
        Assert.Contains($"@page \"{route}\"", page);
        Assert.Contains("@layout TNI.Blazor.Components.Layout.AdminLayout", page);
        Assert.DoesNotContain("DashboardLayout", page);
    }

    [Fact]
    public void AdminPages_UseTypedDedicatedPanelsNotGenericJson()
    {
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("AdminDashboardModel", section);
        Assert.Contains("AdminDocumentRow", section);
        Assert.Contains("AdminMailModel", section);
        Assert.Contains("AdminAuditModel", section);
        Assert.Contains("AdminHealthModel", section);
        Assert.Contains("AdminConfirmDialog", section);
        Assert.Contains("AdminPager", section);
        Assert.DoesNotContain("AdminJsonValue", section);
        Assert.DoesNotContain("JsonElement", section);
    }

    [Fact]
    public void AdminApi_HasEnterpriseControlsAndSafePublicSettings()
    {
        var admin = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("settings/bulk", admin);
        Assert.Contains("mail/dispatch/{id:guid}/retry", admin);
        Assert.Contains("exports/documents.csv", admin);
        Assert.Contains("exports/audit.csv", admin);
        Assert.Contains("monthlyTrend", admin);
        var pub = RepoFile("src", "TNI.API", "Controllers", "PublicSettingsController.cs");
        Assert.Contains("AllowAnonymous", pub);
        Assert.DoesNotContain("Notifications.HrEmail", pub);
        Assert.DoesNotContain("Notifications.FinanceEmail", pub);
    }

    [Fact]
    public void AdminLiveFailRegressions_AreGuarded()
    {
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("OnParametersSetAsync", section);
        Assert.Contains("DefaultSettings", section);
        Assert.Contains("ClearFiltersAsync", section);
        Assert.DoesNotContain("v@doc.VersionNumber", section);
        var admin = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("Closed or draft claims cannot be requeued", admin);
        Assert.Contains("Completed mail jobs cannot be retried", admin);
        Assert.Contains("AuthenticationEmailKind.PasswordReset", admin);
        Assert.Contains(".webp", admin);
    }

    [Fact]
    public void AdminLiveResiduals_AreGuarded()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        // Error UI must start hidden in Admin shell (scoped MainLayout CSS
        // does not apply here, so it showed on every Admin page).
        Assert.Contains("blazor-error-ui", layout);
        Assert.Contains("hidden border-t", layout);
        Assert.Contains("/admin/identity/users", layout);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("IsNullOrWhiteSpace(value)", section);
        Assert.Contains("ChangeWorkflowPageAsync", section);
        Assert.Contains("ChangeProcessingPageAsync", section);
        Assert.Contains("ChangeClaimsPageAsync", section);
        Assert.Contains("AdminExportCounts", section);
        Assert.Contains("ApplicationNumber", section);
        Assert.DoesNotContain("@_total users", section);
        var admin = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("AdminSettingCatalog.Resolve", admin);
        Assert.Contains("exports/counts", admin);
        Assert.Contains("workflowTotal", admin);
        Assert.Contains("processingTotal", admin);
    }

    [Fact]
    public void AdminLayout_HasOwnHeaderSidebarAndAdminGate()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("Admin Application", layout);
        Assert.Contains("admin.tni@yash.com", layout);
        Assert.Contains("TniAdmin", layout);
        Assert.Contains("/admin/users", layout);
        Assert.Contains("/admin/settings", layout);
        Assert.DoesNotContain("Employee Portal", layout);
    }

    [Fact]
    public void AdminSidebar_ScrollsNavAndKeepsProfileSignOutPinned()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        // Nav must be able to shrink and scroll inside the fixed-height
        // sidebar (desktop + mobile drawer) so bottom pages are reachable,
        // while logo/profile/Open employee/Sign out stay pinned.
        Assert.Equal(2, layout.Split("min-h-0 flex-1").Length - 1);
        Assert.Equal(2, layout.Split("overflow-y-auto overscroll-contain").Length - 1);
        Assert.Contains("h-dvh", layout);
        Assert.Contains("shrink-0 border-t", layout);
        Assert.Contains("Open employee application", layout);
        Assert.Contains("Sign out", layout);
    }

    [Fact]
    public void AdminErrorUi_StartsHidden()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("id=\"blazor-error-ui\"", layout);
        Assert.Contains("hidden", layout);
        var css = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor.css");
        Assert.Contains("#blazor-error-ui", css);
        Assert.Contains("display: none", css);
    }

    [Fact]
    public void AdminUi_MatchesEmployeeLayoutButtonsCards()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        var employee = RepoFile("src", "TNI.Blazor", "Components", "Layout", "DashboardLayout.razor");
        // Same shell as employee: w-60 navy sidebar, lg:pl-60 content,
        // background image, white header, shared footer.
        foreach (var shared in new[] { "w-60 flex-col bg-[#071b45] px-4 py-5", "lg:pl-60",
                     "bg-[url('/background.webp')]", "border-b border-blue-100 bg-white shadow-sm",
                     "bg-blue-600 font-semibold text-white shadow-lg shadow-blue-950/20",
                     "text-slate-200 hover:bg-white/10 hover:text-white" })
        {
            Assert.Contains(shared, employee);
            Assert.Contains(shared, layout);
        }
        Assert.DoesNotContain("w-72", layout);
        var css = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor.css");
        // No blanket white/gradient-border recolouring of buttons or cards.
        Assert.DoesNotContain("--admin-gradient", css);
        Assert.DoesNotContain("background-clip: padding-box, border-box", css);
        Assert.DoesNotContain("border: 2px solid transparent", css);
        var hero = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPageHero.razor");
        Assert.Contains("from-[#0b4a8f] via-[#1673c4] to-[#2f97dd]", hero);
        var routes = RepoFile("src", "TNI.Blazor", "Components", "Routes.razor");
        Assert.DoesNotContain("Branding.PrimaryColor", routes);
        Assert.DoesNotContain("tni-branded", routes);
    }

    [Fact]
    public void AdminQaResiduals_SearchNavAuditCounts_AreGuarded()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("role=\"listbox\"", layout);
        Assert.Contains("\"No training applications\":\"No claims\") found for", layout);
        Assert.Contains("ArrowDown", layout);
        Assert.Contains("ArrowUp", layout);
        Assert.Contains("Take(3)", layout);
        Assert.Contains("_navigating", layout);
        // Each Admin page owns its browser title through <PageTitle>; the
        // layout must not race it with a JS setDocumentTitle override.
        Assert.DoesNotContain("setDocumentTitle", layout);
        Assert.Contains("<PageTitle>Admin Dashboard | TNI Admin</PageTitle>",
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "AdminDashboard.razor"));
        Assert.Contains("<PageTitle>Admin Settings | TNI Admin</PageTitle>",
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "AdminSettings.razor"));
        Assert.DoesNotContain("datalist", layout);
        Assert.DoesNotContain("whitespace-nowrap rounded-xl px-3 py-2 text-sm", layout);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("AuditDetails(row.Details)", section);
        Assert.Contains("admin.tni@yash.com", section);
        Assert.Contains("Saarthi.WelcomeMessage", section);
        Assert.Contains("xl:grid-cols-[minmax(0,1fr)_auto]", section);
        Assert.Contains("DisplaySettingLabel", section);
        Assert.DoesNotContain("PrimaryColor", section);
        Assert.Contains("WebP application path", section);
        Assert.Contains("BarPercent", section);
        Assert.Contains("Matching admin actions", section);
        Assert.Contains("OnExportDocumentStatusChangedAsync", section);
        var admin = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("documentsTotal", admin);
        Assert.Contains("adminAuditTotal", admin);
        Assert.Contains("documentStatus", admin);
        Assert.Contains("Math.Min(5000", admin);
        Assert.Contains("CanonicalAuditAction", admin);
        Assert.Contains("GrantHrReviewer", admin);
        Assert.DoesNotContain("AddAudit(\"UpdateSetting\", $\"{request.Key}", admin);
        var back = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniBackButton.razor");
        Assert.Contains("_syncedUri", back);
    }

    [Fact]
    public void AdminEnterpriseShell_ScrollPercentSharedFooterFullWidthIcons()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("tni-scroll-percent", layout);
        Assert.Contains("tni-scroll-percent-value", layout);
        Assert.Contains("tni-sidebar-scroll-fill", layout);
        Assert.Contains("tni-header-gradient-border", layout);
        Assert.Contains("TniEnterpriseFooter IsAdmin", layout);
        Assert.Contains("w-60 flex-col bg-[#071b45]", layout);
        Assert.Contains(":\"Search claims by Application ID, certification or employee\")\"", layout);
        var footer = RepoFile("src", "TNI.Blazor", "Components", "Layout", "TniEnterpriseFooter.razor");
        foreach (var href in new[] { "/admin", "/admin/users", "/admin/hr", "/admin/identity/users", "/admin/claims", "/admin/documents", "/admin/notifications", "/admin/branding", "/admin/policy", "/admin/audit", "/admin/health", "/admin/reports", "/admin/settings" })
            Assert.Contains(href, footer);
        var pager = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPager.razor");
        foreach (var label in new[] { "First page", "Previous page", "Next page", "Last page", "Rows per page" })
            Assert.Contains(label, pager);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("Admin command centre", section);
        Assert.Contains("HeroActions", section);
        Assert.Contains("AskResetPassword", section);
        Assert.Contains("title=\"Download Claims CSV\"", section);
    }

    [Fact]
    public void AdminLiveUi_ScrollSidebarTablesFooter_AreGuarded()
    {
        var js = RepoFile("src", "TNI.Blazor", "wwwroot", "tni-navigation.js");
        // Scroll % must not depend on the Saarthi footer dock (absent in Admin).
        Assert.Contains("function updateScrollPercent()", js);
        Assert.Contains("scrollAdminNavActive", js);
        Assert.Contains("isNewNavigation", js);
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("data-admin-nav", layout);
        Assert.Contains("whitespace-nowrap", layout);
        Assert.Contains("tni-scroll-percent", layout);
        Assert.DoesNotContain("-bottom-5", layout);
        Assert.Contains("@key=\"current\"", layout);
        Assert.DoesNotContain("Administrator only", layout);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("HeadRowClass", section);
        Assert.Contains("sticky right-0", section);
        Assert.DoesNotContain(">Copy</button>", section);
        Assert.Contains("matching claims", section);
        var footer = RepoFile("src", "TNI.Blazor", "Components", "Layout", "TniEnterpriseFooter.razor");
        Assert.DoesNotContain("flex h-6 items-start", footer);
        var pager = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPager.razor");
        Assert.Contains("Showing {First}", pager);
    }
    [Fact]
    public void AdminSearchNavigationPagerExport_Spacing_AreGuarded()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("RegisterLocationChangingHandler", layout);
        Assert.Contains("employeeEmail", layout);
        Assert.Contains("ClearAdminSearch();", layout);
        Assert.Contains("border-blue-600 bg-blue-100", layout);
        Assert.Contains("bg-blue-600 font-semibold text-white", layout);
        var admin = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("x.u.Email.Contains(term)", admin);
        Assert.Contains("employeeEmail", admin);
        var pager = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPager.razor");
        Assert.Contains("whitespace-nowrap", pager);
        Assert.Contains("flex-wrap items-center justify-between", pager);
        Assert.DoesNotContain("overflow-x-auto", pager);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("_audit.Total == 0", section);
        Assert.Contains("@oninput=\"OnSearchInputAsync\"", section);
        Assert.Contains("employee or email", section);
        // Search residuals: uncontrolled list inputs with in-input clear,
        // body never unmounts while navigating, shared notification
        // centre loads immediately and polls so bell counts refresh.
        Assert.Contains("data-admin-list-search", section);
        // DOM-owned while typing: rendered value is the restored
        // initial only (unchanged during entry, so rapid input is
        // never overwritten and no transient placeholder shows);
        // later restores sync through setElementValue.
        Assert.Contains("value=\"@_searchInitial\"", section);
        Assert.Contains("setElementValue", section);
        Assert.Contains("aria-label=\"Clear search\"", section);
        Assert.DoesNotContain("@if (!_navigating)", layout);
        Assert.Contains("<TniNotificationCenter />", layout);
        var centre = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNotificationCenter.razor");
        Assert.Contains("_ = LoadAsync(foreground: !_loaded);", centre);
        Assert.Contains("_ = PollAsync();", centre);
        var navJs = RepoFile("src", "TNI.Blazor", "wwwroot", "tni-navigation.js");
        Assert.Contains("[data-admin-list-search]", navJs);
    }

    [Fact]
    public void AdminDirectSearchNotificationsReports_AreGuarded()
    {
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("ClearSearchOnlyAsync", section);
        Assert.Contains("OnSearchInputAsync", section);
        Assert.Contains("Claims by status", section);
        Assert.Contains("Documents donut", section);
        Assert.Contains("Claims line trend", section);
        Assert.Contains("Mail &amp; approval circles", section);
        Assert.Contains("xl:grid-cols-6", section);
        Assert.Contains("xl:grid-cols-4", section);
        Assert.Contains("min-h-[4.5rem]", section);
        Assert.DoesNotContain("title=\"Search\" aria-label=\"Search\"", section);
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("<TniNotificationCenter />", layout);
        // The shared centre is category-labelled; the API explicitly
        // orders Admin notifications first, then HR, then Employee.
        var notifications = RepoFile("src", "TNI.API", "Controllers", "NotificationsController.cs");
        Assert.Contains("\"Admin\"", notifications);
        Assert.Contains("\"Employee\"", notifications);
        Assert.Contains(".OrderBy(x => x.Category switch { \"Admin\" => 0, \"HR\" => 1, _ => 2 })", notifications);
        Assert.Contains(".ThenByDescending(x => x.At)", notifications);
        var routes = RepoFile("src", "TNI.Blazor", "Components", "Routes.razor");
        Assert.DoesNotContain("Branding.PrimaryColor", routes);
        Assert.DoesNotContain("--tni-gradient", routes);
        Assert.DoesNotContain("tni-branded", routes);
    }


    [Fact]
    public void AdminSidebarSearchResiduals_AreGuarded()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        var css = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor.css");
        // Sidebar scrolls with no visible scrollbar in any browser engine.
        Assert.Contains("scrollbar-width: none", css);
        Assert.Contains("-ms-overflow-style: none", css);
        Assert.Contains("nav[data-admin-nav]::-webkit-scrollbar", css);
        Assert.DoesNotContain("scrollbar-width: thin", css);
        // Every Admin search: working icon button, text input (no native
        // search cross, so only the one in-input clear cross shows),
        // direct typing + Enter already wired through the handlers.
        Assert.Contains("data-admin-search-icon", layout);
        Assert.Contains("@onclick=\"SearchAdmin\"", layout);
        Assert.DoesNotContain("type=\"search\"", layout);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.DoesNotContain("type=\"search\"", section);
        Assert.Contains("role=\"searchbox\"", section);
        Assert.Contains("ActivateSearchAsync", section);
        Assert.True(section.Split("data-admin-search-icon").Length - 1 >= 4);
        var identity = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "IdentityUsers.razor");
        Assert.Contains("data-admin-search-icon", identity);
        Assert.Contains("ActivateSearchAsync", identity);
        Assert.DoesNotContain("type=\"search\"", identity);
        // Shared notification centre closes on Escape/outside click;
        // opening it/search is coordinated so panels do not overlap.
        Assert.Contains("<TniNotificationCenter />", layout);
        var centre = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNotificationCenter.razor");
        Assert.Contains("@onkeydown=\"OnKeyDown\"", centre);
        Assert.Contains("args.Key == \"Escape\"", centre);
        Assert.Contains("Close notifications", centre);
        Assert.Contains("@onclick=\"ToggleAsync\"", centre);
        // Forward after Back: popstate traversal must not truncate stack.
        var navJs = RepoFile("src", "TNI.Blazor", "wwwroot", "tni-navigation.js");
        Assert.Contains("historyTraversal", navJs);
        Assert.Contains("addEventListener('popstate'", navJs);
        // Only a non-traversal (link/programmatic) navigation truncates
        // Forward and pushes a new entry; popstate traversal moves the
        // index within the existing stack instead.
        Assert.Contains("} else if (!traversed) {", navJs);
        Assert.Contains("state.stack = state.stack.slice(0, state.index + 1);", navJs);
        // Save/Reset disabled while pristine; chart labels short/wrapped;
        // audit export button actually downloads.
        Assert.Contains("SettingsDirty", section);
        Assert.Contains("SettingsAtDefaults", section);
        Assert.Contains("break-words font-medium leading-tight", section);
        Assert.Contains("@onclick=\"DownloadAuditAsync\"", section);
        var pager = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPager.razor");
        Assert.Contains("aria-label=\"Last page\"", pager);
        Assert.DoesNotContain(">Last<", pager);
    }

    [Fact]
    public void AdminQaSearchPagerForwardBellReports_AreGuarded()
    {
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        // Global search: synchronous input + background debounce, arrow
        // moves during loading are remembered, Enter navigates
        // synchronously and directly (never waits on the load),
        // clear/Escape cancel pending work, buttons are not label content.
        Assert.Contains("id=\"admin-global-search\"", layout);
        Assert.Contains("ScheduleSuggestions", layout);
        Assert.Contains("_pendingArrowDelta", layout);
        Assert.Contains("_searchLoadTask = DebouncedLoadAsync(cts);", layout);
        Assert.DoesNotContain("await _searchLoadTask", layout);
        Assert.Contains("@onmousedown:preventDefault", layout);
        Assert.DoesNotContain("await LoadSuggestionsAsync();\n    }\n    private static string Text", layout);
        // Bell: shared enterprise notification centre; count only
        // after load (no zero flash), last known kept on failure.
        Assert.Contains("<TniNotificationCenter />", layout);
        var centre = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNotificationCenter.razor");
        Assert.Contains("_loaded && _unread > 0", centre);
        Assert.Contains("never flash back to zero", centre);
        // Search dropdown closes on Escape and outside click anywhere.
        Assert.Contains("CloseAdminOverlays", layout);
        Assert.Contains("tni-notifications-panel", centre);
        var navJs = RepoFile("src", "TNI.Blazor", "wwwroot", "tni-navigation.js");
        Assert.Contains("registerAdminOverlays", navJs);
        Assert.Contains("adminOverlayPointerDown", navJs);
        // Forward after Back: exact pending traversal index, duplicate
        // URLs still move. Back stays within the modelled app stack:
        // browser canGoBack is also true for the external/login entry
        // before a deep link, and the pill then exited the app.
        Assert.Contains("pendingTraversalIndex", navJs);
        Assert.Contains("samePath(state.stack[pendingTraversalIndex], url)", navJs);
        Assert.Contains("canBack: Boolean(state && state.index > 0)", navJs);
        var back = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniBackButton.razor");
        Assert.Contains("args.Location", back);
        Assert.Contains("_syncGate", back);
        // Claims pager: First/Previous usable while loading, responses
        // sequence-guarded, pending search debounce cannot reset paging.
        var pager = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPager.razor");
        Assert.DoesNotContain("|| Loading", pager);
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("_loadSequence", section);
        Assert.Contains("sequence == _loadSequence", section);
        // Reports labels: full status labels on horizontal bars, month
        // labels wrap instead of truncating.
        Assert.Contains("StatusLabel(row.Status)</span><strong", section);
        Assert.DoesNotContain("ShortStatusLabel", section);
        Assert.Contains("break-words leading-tight\" title=\"@month.Month\"", section);
        // Policy label fits one line; Open employee never wraps; bell
        // aria matches the badge; Reset disabled when pristine/default.
        Assert.Contains("text-[13px] tracking-tight", layout);
        Assert.Contains("whitespace-nowrap rounded-lg border border-white/20", layout);
        Assert.Contains("none unread", centre);
        Assert.Contains("aria-hidden=\"true\" class=\"absolute -right-0.5", centre);
        Assert.Contains("SettingValuesEqual", section);
        Assert.Contains("already at application defaults", section);
        var footer = RepoFile("src", "TNI.Blazor", "Components", "Layout", "TniEnterpriseFooter.razor");
        Assert.Contains("Policy & Configuration", footer);
        Assert.DoesNotContain("truncate whitespace-nowrap underline-offset-4", footer);
    }

    [Fact]
    public void AdminBackForwardStateArrowsSearchNotificationsAccess_AreGuarded()
    {
        var section = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        var identity = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "IdentityUsers.razor");
        var navJs = RepoFile("src", "TNI.Blazor", "wwwroot", "tni-navigation.js");
        var back = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniBackButton.razor");
        var layout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        // Back/Forward preserve search/filters/pagination via URL state.
        Assert.Contains("SyncUrlStateAsync", section);
        Assert.Contains("tniNavigation.suppressNextHistoryCover", section);
        Assert.Contains("Q(\"search\")", section);
        Assert.Contains("Page(\"page\")", section);
        Assert.Contains("replaceUrlState", navJs);
        Assert.Contains("history.replaceState", navJs);
        // Stack entries are normalized to absolute URLs: Admin list-state
        // sync passes a relative URL, and mixing relative/absolute made
        // browser Back truncate Forward history.
        Assert.Contains("function absoluteUrl(url)", navJs);
        Assert.Contains("state.stack[state.index] = absoluteUrl(url)", navJs);
        Assert.Contains("state.stack = state.stack.map(absoluteUrl)", navJs);
        // Notification panel: instant open with skeleton/progress loading
        // effect, fuller width, rotating gradient border, cached/deduped
        // loads, optimistic actions, client-side unread filter.
        var notificationCentre = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNotificationCenter.razor");
        Assert.Contains("w-[min(30rem,calc(100vw-1.5rem))]", notificationCentre);
        Assert.Contains("conic-gradient(from_var(--tni-breadcrumb-angle,0deg)", notificationCentre);
        Assert.Contains("[animation:tni-breadcrumb-spin_4s_linear_infinite]", notificationCentre);
        Assert.Contains("tni-notification-loading", notificationCentre);
        Assert.Contains("animate-pulse", notificationCentre);
        Assert.Contains("animate-spin", notificationCentre);
        Assert.Contains("_ = LoadAsync(foreground: !_loaded);", notificationCentre);
        Assert.DoesNotContain("await LoadAsync();\n        }\n    }\n\n    private void Close", notificationCentre);
        Assert.Contains("VisibleItems", notificationCentre);
        Assert.Contains("_lastLoadedUtc", notificationCentre);
        Assert.Contains("ApplyRead(item.Key, read)", notificationCentre);
        Assert.Contains("registerNotificationCentre", notificationCentre);
        Assert.Contains("CloseNotifications", notificationCentre);
        Assert.Contains("registerNotificationCentre", navJs);
        Assert.Contains("tni-notifications-panel", navJs);
        Assert.DoesNotContain("admin-notifications-panel", navJs);
        // Only a real traversal moves the history index; fresh navigation
        // to a visited page is a new entry (no Back skip).
        Assert.Contains("} else if (!traversed) {", navJs);
        // Stale transition: banner cleared on LocationChanged, not render.
        Assert.Contains("stale", layout);
        Assert.Contains("clearSearchText", layout);
        Assert.Contains("_suggestionCache", layout);
        Assert.Contains("pageSize=3", layout);
        // Suggestions respect the applied Claims status/from/to
        // filters (term-only suggestions landed Arrow+Enter on 0
        // results) and the cache is keyed by those filters.
        Assert.Contains("Suggestions must respect the filters already applied on", layout);
        Assert.Contains("var cacheKey = (isTrainingSearch ? \"training|\" : \"claims|\") + term + \"|\" + filterSuffix;", layout);
        Assert.Contains("+ filterSuffix + \"&page=1&pageSize=3\"", layout);
        // Rapid typing: clear never recreates the focused input
        // (@key reset dropped focus and lost DE of DEMO3), and a
        // late value-restore never wipes in-progress typing.
        Assert.DoesNotContain("_searchResetKey", layout);
        // Claims local rapid typing: search applies are serialized/
        // coalesced and a URL sync superseded by continued typing
        // aborts instead of navigating partial text, which reset
        // the section and truncated the typed text and URL.
        Assert.Contains("_searchApplyRunning", section);
        Assert.Contains("_searchApplyPending = true; return;", section);
        Assert.Contains("while (_searchApplyPending)", section);
        Assert.Contains("if (!push && !string.Equals(BuildUrlState(), url, StringComparison.Ordinal))", section);
        // Document viewer speed: streamed binary transfer, no
        // Base64 encode/atob decode before the viewer opens.
        var hrClaimDetailsPage = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor");
        var appShell = RepoFile("src", "TNI.Blazor", "Components", "App.razor");
        Assert.Contains("createTniDocumentUrlFromStream", hrClaimDetailsPage);
        Assert.Contains("DotNetStreamReference", hrClaimDetailsPage);
        Assert.Contains("streamReference.arrayBuffer()", appShell);
        Assert.Contains("tniLastInputAt", navJs);
        Assert.Contains("tniClearedAt", navJs);
        Assert.Contains("Typing guard", navJs);
        var myAppsFetch = RepoFile("src", "TNI.Blazor", "Services", "Applications", "MyApplicationsService.cs");
        Assert.Contains("TimeSpan.FromSeconds(25)", myAppsFetch);
        Assert.Contains("last known list", myAppsFetch);
        Assert.Contains("SyncUrlStateAsync", identity);
        // Arrows correct during load: background loads, predicted state.
        Assert.Contains("_ = LoadCoreAsync(sameDashboardRestore);", section);
        Assert.Contains("historyStateFor", navJs);
        Assert.Contains("RegisterLocationChangingHandler", back);
        Assert.Contains("tniNavigation.historyStateFor", back);
        Assert.DoesNotContain("if (!_canBack) return;", back);
        Assert.DoesNotContain("if (!_canForward) return;", back);
        // Global Enter always navigates synchronously and directly
        // (no awaited suggestion load or JS interop in the Enter
        // path, force-load fallback); Escape cancels pending loads.
        Assert.Contains("CancelPendingSearch", layout);
        Assert.Contains("Enter always navigates directly", layout);
        Assert.Contains("NavigateToClaimsSearch(term)", layout);
        Assert.Contains("Navigation.NavigateTo(url, forceLoad: true)", layout);
        Assert.Contains("Enter is never a dead end", layout);
        // Enter is owned by JS (anchor-click SPA navigation) and
        // never reaches the Blazor keydown handler, whose NavigateTo
        // repeatedly faulted the circuit live.
        Assert.Contains("Global-search Enter is handled here, deterministically", navJs);
        Assert.Contains("event.stopPropagation();", navJs);
        // Both shells use the layout-stamped authorized target
        // (Claims/HR queue normally, the Training list on training
        // pages), falling back to Claims / own applications.
        Assert.Contains("target.dataset.globalSearchTarget", navJs);
        Assert.Contains("target.id === 'admin-claim-search' ? '/admin/claims' : '/applications'", navJs);
        Assert.Contains("selected.click()", navJs);
        // Root cause: NavigateTo("/admin/claims?…") leading slash
        // makes TargetLocation relative and ToBaseRelativePath
        // throws in the location-changing handler, faulting the
        // circuit. All layouts parse locations via RelativePath.
        Assert.Contains("RelativePath(context.TargetLocation)", layout);
        Assert.Contains("Uri.TryCreate(uri, UriKind.Absolute", layout);
        Assert.DoesNotContain("ToBaseRelativePath(context.TargetLocation)", layout);
        // Exact Admin full access; stray TniAdmin role never enough.
        var policy = RepoFile("src", "TNI.Domain", "Policies", "TniAdminPolicy.cs");
        Assert.Contains("IsExactAdmin", policy);
        Assert.Contains("HasHrAccess", policy);
        Assert.Contains("HrReviewerOrExactAdmin", policy);
        var hrApi = RepoFile("src", "TNI.API", "Controllers", "HrClaimsController.cs");
        Assert.Contains("TniAdminPolicy.HrAccessPolicy", hrApi);
        Assert.DoesNotContain("[Authorize(Roles = \"HRReviewer\")]", hrApi);
        var hrPage = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaims.razor");
        Assert.Contains("TniAdminPolicy.HrAccessPolicy", hrPage);
        // Enterprise notifications API + centre + sound.
        var notifications = RepoFile("src", "TNI.API", "Controllers", "NotificationsController.cs");
        Assert.Contains("api/notifications", notifications);
        Assert.Contains("read-all", notifications);
        Assert.Contains("\"clear\"", notifications);
        Assert.Contains("IsDerivedForCallerAsync", notifications);
        var centre = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNotificationCenter.razor");
        Assert.Contains("Mark all read", centre);
        Assert.Contains("Clear all", centre);
        Assert.Contains("OpenDetailAsync", centre);
        Assert.Contains("DismissAsync", centre);
        Assert.Contains("notificationSound", navJs);
        Assert.Contains("tni-notification-sound-muted", navJs);
        var toasts = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniToasts.razor");
        Assert.Contains("notificationSound.play", toasts);
        // Employee dashboard: deduped, bounded load.
        var dashboard = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Dashboard.razor");
        Assert.Contains("CancellationTokenSource(TimeSpan.FromSeconds(20))", dashboard);
        var myAppsService = RepoFile("src", "TNI.Blazor", "Services", "Applications", "MyApplicationsService.cs");
        Assert.Contains("_inFlight", myAppsService);
        // Notification speed: short per-user server cache, typed enum
        // predicates (index seeks, no Status.ToString()), one-round-trip
        // Admin counts, own-application IDs resolved before events.
        Assert.Contains("IMemoryCache", notifications);
        Assert.Contains("TimeSpan.FromSeconds(10)", notifications);
        Assert.Contains("cache.Remove(CacheKey(userId))", notifications);
        Assert.DoesNotContain("Status.ToString() == \"Failed\"", notifications);
        Assert.Contains("TniProcessingJobStatus.Failed", notifications);
        Assert.Contains("TniReportDispatchStatus.Failed", notifications);
        Assert.Contains("TniReportEmailDeliveryStatus.Failed", notifications);
        Assert.Contains("ownAppIds.Contains(e.ApplicationId)", notifications);
        var apiProgram = RepoFile("src", "TNI.API", "Program.cs");
        Assert.Contains("AddMemoryCache", apiProgram);
        // Bell shows a loading effect while loading and restores the
        // circuit-scoped cache instead of reloading on layout switch.
        Assert.Contains("aria-busy", centre);
        Assert.Contains("Loading notifications", centre);
        // Header spinner is a true circular ring centred on the bell,
        // shown only for genuine foreground loading: the previous
        // full-button rounded-square border rotated inaccurately,
        // the bell pulsed, and the 60-second poll / post-mutation
        // reconciliation spun it while counts were already shown.
        Assert.Contains("size-7 animate-spin rounded-full border-2 border-blue-100 border-t-blue-600", centre);
        Assert.Contains("absolute inset-0 grid place-items-center", centre);
        Assert.DoesNotContain("absolute inset-0 animate-spin rounded-xl", centre);
        Assert.DoesNotContain("size-5 @(_loading ? \"animate-pulse", centre);
        Assert.Contains("_foregroundLoading", centre);
        Assert.Contains("LoadAsync(foreground: !_loaded)", centre);
        Assert.Contains("LoadAsync(force: true, foreground: true)", centre);
        Assert.Contains("await LoadAsync();", centre);
        Assert.Contains("NotificationCenterState", centre);
        Assert.Contains("RestoreFromState", centre);
        Assert.Contains("State.LoadTask", centre);
        var blazorProgram = RepoFile("src", "TNI.Blazor", "Program.cs");
        Assert.Contains("AddScoped<NotificationCenterState>()", blazorProgram);
        // Back/Forward pill: never disabled while history state is
        // unknown/loading, and location-changing never blocks on JS.
        Assert.Contains("_historyKnown && !_canBack", back);
        Assert.Contains("_historyKnown && !_canForward", back);
        Assert.Contains("PredictHistoryStateAsync", back);
        Assert.Contains("return ValueTask.CompletedTask;", back);
        // No N+1: roles/HR set in one query, bulk settings one query,
        // dashboard/health counts aggregated, typed enum predicates,
        // empty filter values never fail binding.
        var admin = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("RolesForUsersAsync", admin);
        Assert.DoesNotContain("await _users.GetRolesAsync", admin);
        Assert.DoesNotContain("GetUsersInRoleAsync", admin);
        Assert.DoesNotContain(".Status.ToString() ==", admin);
        Assert.Contains("ParseBool", admin);
        Assert.Contains("ParseDate", admin);
        Assert.Contains("existingByKey", admin);
        Assert.Contains("admin:health-db", admin);
        Assert.Contains("admin:audit-actions", admin);
        var identityApi = RepoFile("src", "TNI.API", "Controllers", "AdminIdentityController.cs");
        Assert.Contains("hrUserIds", identityApi);
        Assert.DoesNotContain("IsInRoleAsync", identityApi);
        Assert.DoesNotContain("IsInRoleAsync", admin);
        Assert.Contains("api/admin/identity-access", identityApi);
        var identityPage = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "IdentityUsers.razor");
        Assert.Contains("@page \"/admin/identity-access\"", identityPage);
        Assert.Contains("TniSkeleton", identityPage);
        // Skeleton loading on Admin/employee/HR pages, stale data kept,
        // transient 502 GET retry.
        Assert.Contains("TniSkeleton", section);
        var skeleton = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniSkeleton.razor");
        Assert.Contains("animate-pulse", skeleton);
        Assert.Contains("TniSkeletonVariant.Table", skeleton);
        Assert.Contains("TniSkeletonVariant.Dashboard", skeleton);
        Assert.Contains("TniSkeletonVariant.Details", skeleton);
        Assert.Contains("TniSkeletonVariant.Form", skeleton);
        Assert.Contains("TniSkeletonVariant.Chart", skeleton);
        Assert.Contains("TniSkeletonVariant.Timeline", skeleton);
        Assert.Contains("TniSkeletonVariant.Settings", skeleton);
        var trainingList = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TrainingApplicationList.razor");
        Assert.Contains("Loading training applications", trainingList);
        Assert.Contains("Variant=\"TniSkeletonVariant.Table\" Columns=\"8\"", trainingList);
        Assert.Contains("bg-white/95", trainingList);
        var trainingApi = RepoFile("src", "TNI.API", "Controllers", "TrainingApplicationsController.cs");
        Assert.Contains("application/pdf", trainingApi);
        Assert.Contains("sponsorshipPdf.Generate", trainingApi);
        Assert.DoesNotContain(".txt", trainingApi);
        Assert.Contains("stale-while-", section);
        var apiClient = RepoFile("src", "TNI.Blazor", "Services", "Authentication", "AuthenticatedApiClient.cs");
        Assert.Contains("HttpStatusCode.BadGateway", apiClient);
        // Review-status batch queries (no per-document/report N+1).
        var review = RepoFile("src", "TNI.Application", "Features", "Applications", "Queries",
            "GetEmployeeReviewStatus", "GetEmployeeReviewStatusQueryHandler.cs");
        Assert.Contains("GetAnalysedDocumentIdsAsync", review);
        Assert.Contains("GetByReportIdsAsync", review);
        Assert.DoesNotContain("GetLatestByDocumentIdAsync(document.Id", review);
        Assert.DoesNotContain("GetByReportIdAsync(report.Id", review);
        // Bell interactive during dashboard load: no prerender holding
        // the page dead until slow API loads finish.
        var app = RepoFile("src", "TNI.Blazor", "Components", "App.razor");
        Assert.Contains("InteractiveServerRenderMode(prerender: false)", app);
        Assert.DoesNotContain("RenderMode.InteractiveServer\" />", app);
        // Dashboard speed: short server cache for aggregates.
        Assert.Contains("admin:dashboard:", admin);
        Assert.Contains("TimeSpan.FromSeconds(15)", admin);
        // Stale Back content: previous body hidden/covered behind a
        // skeleton while navigating, cleared on cancel/timeout.
        Assert.Contains("ClearNavigatingAfterTimeoutAsync", layout);
        Assert.Contains("context.CancellationToken.Register", layout);
        var dashboardLayout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "DashboardLayout.razor");
        Assert.Contains("ClearNavigatingAfterTimeoutAsync", dashboardLayout);
        Assert.Contains("context.CancellationToken.Register", dashboardLayout);
        Assert.Contains("TniSkeleton", dashboardLayout);
        // Skeleton only, no plain loading banners/text; shell
        // transition skeleton on Admin<->employee open; stable badge.
        Assert.Contains("_shellTransition", layout);
        Assert.Contains("_shellTransition", dashboardLayout);
        Assert.DoesNotContain("Loading @currentTitle", layout);
        Assert.Contains("sr-only", skeleton);
        Assert.Contains("tabular-nums", centre);
        Assert.Contains("opacity-0", centre);
        Assert.DoesNotContain("Loading notifications…", centre);
        // QA: claims pager keeps total on error, global search never
        // caches empty/no-claims, opening a notification is not
        // auto-read, pending counts match HR queue, HR/Identity/
        // Documents skeletons render immediately (background load).
        Assert.Contains("Keep last _total", section);
        Assert.Contains("Never cache an empty result", layout);
        Assert.Contains("ApprovalReference.Contains(term)", admin);
        Assert.Contains("must not auto-mark it read", centre);
        Assert.Contains("take=100", centre);
        Assert.Contains("DocumentReviewRequired\").Sum", admin);
        var hrClaims = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaims.razor");
        Assert.Contains("_ = LoadQueueAsync();", hrClaims);
        var documentsPage = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Documents.razor");
        Assert.Contains("_ = LoadWorkspaceAsync();", documentsPage);
        Assert.Contains("private bool _loading = true;", identityPage);
        // Cold load: immediate static skeleton shell (prerender off was
        // a blank white page), removed once the real app renders, and
        // no competing hero-image preload on every page.
        Assert.Contains("tni-boot-shell", app);
        Assert.Contains("Loading TNI Intelligence", app);
        Assert.Contains("MutationObserver", app);
        // Initial skeleton is route-shaped (not one generic dashboard
        // shell) and hands off to the page skeleton/real content:
        // back-pill title alone must not drop it into a blank frame,
        // and it must not cover the rendered page skeleton (mixed).
        Assert.Contains("Route-shaped boot skeleton", app);
        Assert.Contains("bootShape", app);
        Assert.Contains("data-tni-skeleton", app);
        Assert.Contains("data-tni-back-pill", app);
        // Admin filtered-empty wording only when a filter is applied.
        Assert.Contains("HasActiveListFilter", section);
        Assert.Contains("No records match the current search or filters", section);
        Assert.DoesNotContain("Title=\"No matching claims\" Message=\"Try changing", section);
        Assert.DoesNotContain("title-background.webp\" fetchpriority", app);
        // Dashboard speed: one in-flight aggregate build per cache key,
        // Reports counts/charts fetched in parallel.
        Assert.Contains("DashboardGates", admin);
        Assert.Contains("Task.WhenAll(countsTask, reportTask)", section);
        // Employee global search: Enter always navigates (selected or
        // typed term), Escape/clear fully reset and close, dropdown
        // cannot block navigation, no label-wrapped buttons, search
        // data load is not abandoned after a short timeout.
        Assert.Contains("employee-global-search", dashboardLayout);
        Assert.Contains("Enter always navigates", dashboardLayout);
        Assert.Contains("MatchGlobalResults", dashboardLayout);
        // HR/exact-Admin in the employee shell: global search must
        // cover all reviewable claims, not only their own (DEMO3 /
        // full Application ID found nothing while Admin worked),
        // and explicit HR search must include closed claims.
        Assert.Contains("HasHrAccess(authState.User)", dashboardLayout);
        Assert.Contains("LoadHrGlobalResultsAsync", dashboardLayout);
        Assert.Contains("data-global-search-target", dashboardLayout);
        Assert.Contains("target.dataset.globalSearchTarget", navJs);
        // Employee magnifying-glass icon is a submit control like
        // Enter (mirrors Admin SearchAdmin), not a decorative svg
        // that only sat there while suggestions stayed open; and
        // a suggestion click hides the listbox synchronously in
        // JS instead of leaving it open until the render
        // round-trip. Icon/suggestion navigation preserves the
        // filters already applied on the target page.
        Assert.Contains("data-employee-search-icon", dashboardLayout);
        Assert.Contains("@onclick=\"SearchEmployee\"", dashboardLayout);
        Assert.Contains("private void SearchEmployee()", dashboardLayout);
        Assert.Contains("TryTargetQuery(target, out var kept, out var fragment)", dashboardLayout);
        Assert.Contains("#employee-global-search [role=\"option\"]", navJs);
        Assert.DoesNotContain("pointer-events-none absolute left-3 top-1/2 h-4 w-4", dashboardLayout);
        // Dropdown must not reopen after icon/Enter/suggestion
        // submit: every close path cancels pending suggestion
        // work and bumps the sequence (Admin CancelPendingSearch
        // mirror), the listbox never renders while dismissed,
        // and a late queued oninput from the submitted typing
        // is ignored instead of resetting the dismissed state.
        Assert.Contains("CancelPendingGlobalSearch", dashboardLayout);
        Assert.Contains("MarkGlobalSearchSubmitted(term)", dashboardLayout);
        Assert.Contains("MarkEmployeeSearchSubmitted", dashboardLayout);
        Assert.Contains("MarkEmployeeSearchSubmitted', term", navJs);
        // Rapid icon/Enter still reopened it: the late queued
        // oninput can arrive seconds later with a non-prefix
        // value, so the server ignores every oninput while a
        // submit is recorded and only genuine post-submit
        // typing (JS capture-phase resume, dispatched before
        // the Blazor oninput) clears the guard. Client-side
        // suppression stamps the submit synchronously on
        // Enter/icon/suggestion and re-hides any re-rendered
        // dropdown node until that resume.
        Assert.Contains("IsLateSubmittedInput()", dashboardLayout);
        Assert.DoesNotContain("IsSubmittedPrefix", dashboardLayout);
        Assert.Contains("ResumeEmployeeSearchTyping", dashboardLayout);
        Assert.Contains("suppressEmployeeSearchDropdown", navJs);
        Assert.Contains("resumeEmployeeSearchDropdown", navJs);
        Assert.Contains("[data-employee-search-icon]", navJs);
        Assert.Contains("pendingEmployeeSearchState", navJs);
        Assert.Contains("@if (!_searchDropdownDismissed && _globalResults.Count > 0)", dashboardLayout);
        var hrQueueController = RepoFile("src", "TNI.API", "Controllers", "HrClaimsController.cs");
        Assert.Contains("explicit search", hrQueueController);
        Assert.Contains("ApprovalReference", hrQueueController);
        // Employee Forward after a typed 404 URL: the full-load
        // Back reloads the document, so popstate/pending index are
        // gone and syncHistory truncated Forward + pushed a
        // duplicate. The back_forward navigation type identifies
        // that first sync exactly once.
        Assert.Contains("back_forward", navJs);
        Assert.Contains("fullLoadTraversal", navJs);
        Assert.Contains("initialHistorySyncDone", navJs);
        // Employee filtered list must not stay empty for partial /
        // multi-field / category / status terms that Admin, HR and
        // global search already match (e.g. "Azur Microsoft").
        var myApplicationsList = RepoFile("src", "TNI.Blazor", "Components", "Applications", "MyApplicationsList.razor");
        Assert.Contains("tokens.All(token =>", myApplicationsList);
        Assert.Contains("x.Category", myApplicationsList);
        Assert.Contains("x.Category", dashboardLayout);
        Assert.Contains("RelativePath(context.TargetLocation)", dashboardLayout);
        Assert.DoesNotContain("ToBaseRelativePath(context.TargetLocation)", dashboardLayout);
        Assert.Contains("clearSearchParam", dashboardLayout);
        Assert.Contains("pointer-events-none absolute left-0 top-full", dashboardLayout);
        Assert.DoesNotContain("TimeSpan.FromSeconds(3)", dashboardLayout);
        Assert.Contains("clearSearchParam", navJs);
        // Admin/employee global search Enter is synchronous direct
        // NavigationManager navigation: no awaited suggestion load,
        // no JS/history interop, no input recreation racing the
        // navigation (the async Enter path faulted the circuit live
        // with the unexpected-error UI and a dead dropdown). Escape
        // closes deterministically from the document handler too.
        // Search Enter needs no keydown skeleton: the anchor click
        // and the pushState wrapper cover the transition.
        Assert.Contains("private void OnAdminSearchKeyDown", layout);
        Assert.Contains("NavigateToClaimsSearch", layout);
        Assert.DoesNotContain("WaitAsync", layout);
        Assert.Contains("private void HandleSearchKeyDown", dashboardLayout);
        Assert.Contains("NavigateToGlobalSearch", dashboardLayout);
        Assert.DoesNotContain("replaceUrlState\", target", dashboardLayout);
        Assert.Contains("Always close deterministically", navJs);
        Assert.Contains("Always dismiss deterministically", navJs);
        Assert.Contains("no keydown skeleton is needed", navJs);
        // Bell panel must not block Settings/sidebar navigation, nav
        // skeleton is opaque (no faded stale page), Back never exits
        // the modelled app stack to the external/login entry, and
        // the transition skeleton ends only when the router
        // supplies the target Body fragment (LocationChanged fires
        // when navigation starts, before the body swap, so ending
        // there revealed the previous section).
        Assert.Contains("No click-blocking backdrop", centre);
        Assert.Contains("pointer-events-none fixed inset-0", centre);
        Assert.Contains("background:linear-gradient(180deg,#eff6ff,#ffffff)", navJs);
        Assert.DoesNotContain("rgba(239,246,255,.92)", navJs);
        Assert.Contains("canGoBack is also true for the external/login entry", navJs);
        Assert.Contains("armPendingTraversalReset", navJs);
        Assert.Contains("_bodyBeforeNavigation", layout);
        Assert.Contains("_bodyBeforeNavigation", dashboardLayout);
        Assert.Contains("Never end the transition here", layout);
        Assert.Contains("Never end the transition here (see AdminLayout)", dashboardLayout);
        Assert.Contains("contentProof", navJs);
        // Global search Enter/dropdown-block root causes: outside
        // close cancels the pending debounce (it reopened the
        // dropdown over navigation), status text inside the
        // pointer-events-none dropdown is itself click-through
        // (child default auto blocked clicks), suggestion JSON
        // parsing tolerates null/non-string fields, and employee
        // search closes on outside click/Escape with Enter fallback.
        Assert.Contains("CancelPendingSearch();", layout);
        // Disposed-CTS root cause: ScheduleSuggestions/Dispose
        // disposed the debounce CTS but left the field pointing at
        // it, so CancelPendingSearch (OnLocationChanged) threw
        // ObjectDisposedException. Cancel + null only; the owning
        // debounce task disposes its own CTS in finally. Same
        // pattern in the employee layout.
        Assert.DoesNotContain("_searchDebounceCts?.Dispose()", layout);
        Assert.DoesNotContain("_searchDebounceCts?.Dispose()", dashboardLayout);
        Assert.Contains("if (ReferenceEquals(_searchDebounceCts, cts)) _searchDebounceCts = null;", layout);
        Assert.Contains("if (ReferenceEquals(_searchDebounceCts, cts)) _searchDebounceCts = null;", dashboardLayout);
        Assert.Contains("pointer-events-none px-4 py-3", layout);
        Assert.Contains("JsonValueKind.String", layout);
        Assert.Contains("CloseEmployeeGlobalSearch", dashboardLayout);
        Assert.Contains("registerEmployeeSearch", dashboardLayout);
        Assert.Contains("registerEmployeeSearch", navJs);
        Assert.Contains("employeeSearchPointerDown", navJs);
        Assert.Contains("pointer-events-none text-sm font-semibold", dashboardLayout);
        // Immediate skeleton on navigation click (capture phase,
        // before the Blazor round-trip) so no stale frame shows;
        // hands off to the layout skeleton / target page, and a
        // guard dialog removes it.
        Assert.Contains("showNavigationSkeleton", navJs);
        Assert.Contains("tni-nav-skeleton", navJs);
        Assert.Contains("navigationTargetPath", navJs);
        Assert.Contains("data-no-nav-skeleton", navJs);
        // Transition skeleton is bounded to the main content column:
        // the old full-viewport overlay was clipped by the fixed
        // sidebar and covered the sticky header/footer.
        Assert.Contains("Bound the skeleton to the main content column only", navJs);
        Assert.Contains("main?.getBoundingClientRect()", navJs);
        Assert.Contains("let top = Math.min(headerBottom,", navJs);
        Assert.DoesNotContain("position:fixed;inset:0;z-index:35", navJs);
        // Forward disabled/no-op root causes: stale async prediction/
        // sync for the previous page overwrote the current arrows and
        // truncated the stack, and goForward dead-ended when the
        // custom stack desynced from browser history. Stale results
        // are sequence/path guarded, stale syncs cannot mutate the
        // stack, browser availability wins for the current entry,
        // and Forward falls back to browser traversal.
        Assert.Contains("_historyRequestSequence", back);
        Assert.Contains("UrlKey(targetLocation)", back);
        Assert.Contains("UrlKey(url)", back);
        Assert.Contains("Stale async sync guard", navJs);
        Assert.Contains("browserHistoryState", navJs);
        Assert.Contains("window.navigation?.canGoForward === false", navJs);
        // Rapid Forward/Back + employee 404 Forward enabled: an
        // intermediate landing wiped the pending traversal target,
        // same-path intermediate entries overwrote the final query
        // entry, extra rapid clicks at the stack end/start called
        // browser traversal again, and the pill ignored a false
        // goForward/goBack result, leaving Forward enabled-but-dead
        // at the 404 stack end. Pending target is preserved until
        // reached, overshoot clicks return false, and the pill
        // honours false by disabling the arrow. Stale guard is
        // full path+query, not path only.
        Assert.Contains("Rapid Back/Forward: an intermediate landing must not wipe", navJs);
        Assert.Contains("pendingAfterCap", navJs);
        Assert.Contains("Rapid Forward already traversing to the stack end", navJs);
        Assert.Contains("Rapid Back already traversing to the stack start", navJs);
        Assert.Contains("Full path+query key, not path only", back);
        Assert.Contains("employee 404 entry is the stack end", back);
        Assert.Contains("_canForward = false;", back);
        Assert.Contains("_canBack = false;", back);
        // Footer width/copyright: inner cap matches the main content
        // box (1600px incl. lg:px-8 = 1536px) inside the same padding,
        // and a balanced grid centres the copyright in the full
        // footer width instead of the space left after the tagline.
        var enterpriseFooter = RepoFile("src", "TNI.Blazor", "Components", "Layout", "TniEnterpriseFooter.razor");
        Assert.Contains("max-w-[1536px]", enterpriseFooter);
        Assert.DoesNotContain("max-w-[1600px]", enterpriseFooter);
        Assert.DoesNotContain("lg:px-10", enterpriseFooter);
        Assert.Contains("grid-cols-[minmax(0,1fr)_auto_minmax(0,1fr)]", enterpriseFooter);
        Assert.Contains("id=\"tni-footer-copyright\"", enterpriseFooter);
        // Blank transitions / active sidebar lag / footer hidden:
        // scrolled into the footer, main-bounded overlay height was
        // zero and the layout skeleton off-viewport (blank); scroll
        // to top on click with guard-dialog scroll restore, never
        // cover the footer, mark the sidebar item active
        // optimistically in JS, employee active follows the
        // navigation target, mains flex-1 so the footer does not
        // jump under the skeleton, and the boot shell represents
        // the footer instead of covering it on initial load.
        Assert.Contains("Blank-transition root cause", navJs);
        Assert.Contains("mainRect.bottom < headerBottom + 320", navJs);
        Assert.Contains("restoreScrollY", navJs);
        Assert.Contains("Never cover the footer", navJs);
        Assert.Contains("markSidebarActive", navJs);
        Assert.Contains("Optimistic sidebar active state", navJs);
        Assert.Contains("Active sidebar item follows the navigation target", dashboardLayout);
        Assert.Contains("_navigatingTarget\n                    ?? RelativePath(Navigation.Uri)", dashboardLayout);
        Assert.Contains("max-w-[1600px] flex-1", layout);
        Assert.Contains("max-w-[1600px] flex-1", dashboardLayout);
        Assert.Contains("boot-foot", app);
        Assert.Contains("Footer placeholder", app);
        // Open employee blank (Saarthi only) / footer absent /
        // active both / rapid Forward stale: the JS skeleton
        // hand-off compared aria-busy to lowercase 'true' while
        // the layouts rendered the bool value, so the opaque
        // overlay stayed over main/header/footer; the overlay
        // also extended past the viewport over the footer, the
        // optimistic active mark updated only one nav copy, and a
        // superseded history sync still called syncHistory with a
        // stale URL. Layouts render lowercase aria-busy, JS accepts
        // any non-false value and polls for arrival, the overlay
        // is viewport-capped, every nav copy is marked, and stale
        // syncs return before calling syncHistory.
        Assert.Contains("aria-busy=\"@((_navigating || _shellTransition).ToString().ToLowerInvariant())\"", layout);
        Assert.Contains("aria-busy=\"@((_navigating || _shellTransition).ToString().ToLowerInvariant())\"", dashboardLayout);
        Assert.Contains("busyValue.toLowerCase() !== 'false'", navJs);
        Assert.Contains("poll = window.setInterval(() => { positionOverlay(); check(); }, 100)", navJs);
        Assert.Contains("bottom = Math.min(bottom, window.innerHeight)", navJs);
        Assert.Contains("aside nav a[href], nav[data-admin-nav] a[href]", navJs);
        Assert.Contains("in every sidebar copy", navJs);
        Assert.Contains("A superseded sync must not call syncHistory at all", back);
        // Immediate stale frame / rapid wrong landing / blank frames:
        // (1) JS overlay removed on URL arrival before the DOM swap
        // and on busy already present at click; a superseded
        // overlay's poll removed the rapid second click's overlay;
        // browser Back had no click to cover; same-path query links
        // and suggestion buttons got no skeleton. (2) Stale sync
        // guard was path-only, so an old search/page query overwrote
        // the final entry; prediction shared the sync sequence and
        // superseded the final landing sync; render duplicates
        // reported fresh same-path navigation as not-new; duplicate
        // URLs always resolved forward. (3) Overlay geometry could
        // be zero/tiny-height, and the boot shell vanished when the
        // empty layout shell first rendered.
        Assert.Contains("URL arrival alone is not arrival of the page", navJs);
        Assert.Contains("navSkeletonGeneration", navJs);
        Assert.Contains("showNavigationSkeleton(window.location.pathname, true)", navJs);
        // 9ac09b6 residuals: layouts awaited Task.Delay(30) inside
        // LocationChanging, blocking the router swap under the new
        // URL (immediate stale content/active) and letting rapid
        // Back/Forward traversals cancel/revert (blank/wrong
        // landing); popstate/pill traversals never marked the
        // sidebar active; the JS overlay handed off before the
        // layout skeleton painted; a swallowed sidebar click
        // (Audit from Policy) had no recovery; unconditional
        // scrollIntoView shifted the sidebar under the click.
        Assert.DoesNotContain("await Task.Delay(30)", layout);
        Assert.DoesNotContain("await Task.Delay(30)", dashboardLayout);
        Assert.Contains("Never block navigation here", layout);
        Assert.Contains("markNavigationTarget(window.location.pathname)", navJs);
        Assert.Contains("markNavigationTarget(new URL(pendingTraversalUrl", navJs);
        // Superseded by the b775071 frame-timing fix below: handing
        // off on the busy frame left the layout's premature busy
        // clear onto the previous section uncovered.
        Assert.DoesNotContain("busyHandoffScheduled", navJs);
        Assert.Contains("Never hand off to the layout skeleton", navJs);
        Assert.Contains("Lost-click watchdog", navJs);
        Assert.Contains("watchdogNavigation = true", navJs);
        Assert.Contains("linkRect.bottom > navRect.bottom", navJs);
        // a1942b6 residual immediate stale frame: programmatic
        // NavigateTo had no anchor click, so pushState changed the
        // URL over the previous page; busy from a previous
        // transition handed the overlay off early on popstate; and
        // any unrelated main mutation after URL arrival removed the
        // overlay before the body swap.
        Assert.Contains("history.pushState = (state, title, url)", navJs);
        Assert.Contains("history.replaceState = (state, title, url)", navJs);
        Assert.Contains("coverHistoryNavigation", navJs);
        Assert.Contains("sawBusyCycle", navJs);
        Assert.Contains("A main-content change is not proof of the swap", navJs);
        Assert.DoesNotContain("busy && (!busyAtStart || arrived)", navJs);
        // Dashboard bottom pair: audit details wrap multi-line while
        // claim rows truncate, so grid stretch left a huge empty gap
        // in the Recent claims card. The audit content fills the row
        // absolutely at xl (claims card sets the height), its list
        // scrolls internally and its pager stays pinned: both cards
        // exactly equal, data/pagination preserved, stacked below xl.
        Assert.Contains("xl:absolute xl:inset-0", section);
        Assert.Contains("xl:min-h-0 xl:flex-1 xl:overflow-y-auto", section);
        // View all arrow icon rendered above the text (block SVG in
        // an inline anchor); both links are inline-flex centred.
        Assert.Contains("inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap text-sm font-semibold text-blue-700 hover:underline\" href=\"/admin/claims\"", section);
        Assert.Contains("inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap text-sm font-semibold text-blue-700 hover:underline\" href=\"/admin/audit\"", section);
        // Dashboard timeline range selector + period drill-down:
        // Last day/7 days/month/6 months/custom, grouped SQL buckets
        // (claims/users/documents, no per-bucket query), validation,
        // skeleton, clickable periods with paged exact-period lists.
        var adminController = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("dashboard/timeline", adminController);
        Assert.Contains("dashboard/timeline/drill", adminController);
        Assert.Contains("EF.Functions.DateDiffHour", adminController);
        Assert.Contains("EF.Functions.DateDiffDay", adminController);
        Assert.Contains("EF.Functions.DateDiffMonth", adminController);
        Assert.Contains("Custom range cannot exceed 5 years", adminController);
        Assert.Contains("TimelineRanges", section);
        Assert.Contains("Last day", section);
        Assert.Contains("Last 7 days", section);
        Assert.Contains("ApplyCustomTimelineAsync", section);
        Assert.Contains("SelectTimelineBucketAsync", section);
        Assert.Contains("CloseTimelineDrill", section);
        Assert.Contains("Loading timeline…", section);
        Assert.Contains("Loading period details…", section);
        Assert.Contains("trendRange", section);
        // 779a8a2 residuals: timeline labels overflowed 4.75rem
        // nowrap buckets; buckets were UTC while drill dates are
        // local; custom reload showed the previous range; watchdog
        // duplicated slow intercepted clicks (Back same page, then
        // exit); pill title stayed above the skeleton; page-2 cards
        // shrank/clipped audit; current-documents stat vs all-version
        // uploads looked like a count mismatch; drill had no URL
        // state/scroll/equal cards and stale pages returned empty.
        Assert.Contains("min-w-32 flex-1", section);
        Assert.DoesNotContain("min-w-[4.75rem]", section);
        Assert.Contains("tzOffsetMinutes", adminController);
        Assert.Contains("userTimeZoneOffsetMinutes", navJs);
        Assert.Contains("never show the previous range as current", section);
        Assert.Contains("clickEvent.defaultPrevented", navJs);
        Assert.Contains("Cover from below the header", navJs);
        Assert.Contains("Re-mark the final target", navJs);
        Assert.Contains("DashboardCardHeightStyle", section);
        Assert.Contains("Current documents", section);
        Assert.Contains("document uploads (all versions)", section);
        Assert.Contains("bucketStart", section);
        Assert.Contains("pushUrlState", navJs);
        Assert.Contains("scrollIntoViewById", navJs);
        Assert.Contains("ClampPage", adminController);
        // ecab806 residuals: bare custom reload labelled/loaded as
        // Last 6 months; pending bucket re-opened drill after rapid
        // range change; hour buckets had no date/timezone and no
        // scroll affordance; fixed card height gapped page 2/drill;
        // notification badge auto-changed from stale cached state;
        // transition overlay timed out onto the stale page.
        Assert.Contains("CanLoadTimeline", section);
        Assert.Contains("Choose From and To dates, then Apply range", section);
        Assert.Contains("Restore once only", section);
        Assert.Contains("OnCustomTimelineDateChanged", section);
        Assert.Contains("dd MMM HH:00", adminController);
        Assert.Contains("your time (UTC", section);
        Assert.Contains("Scroll sideways to see all", section);
        Assert.Contains("actual Recent claims row count", section);
        var notificationsController = RepoFile("src", "TNI.API", "Controllers", "NotificationsController.cs");
        Assert.Contains("Only the raw", notificationsController);
        Assert.Contains("read/dismiss state is applied fresh", notificationsController);
        // Mutation version lives in shared circuit state so every bell
        // instance discards pre-mutation snapshots, not a local field.
        Assert.Contains("State.MutationVersion", centre);
        Assert.Contains("data-current-path", layout);
        Assert.Contains("data-current-path", dashboardLayout);
        Assert.Contains("renderedTarget", navJs);
        Assert.DoesNotContain("elapsed > 2500", navJs);
        // e4eb63c QA residuals: section navigation showed the
        // previous section for a frame (LocationChanged cleared
        // the transition before the router body swap); timeline
        // range/drill URL pushes flashed the whole-dashboard
        // skeleton and scrolled to top (pushState wrapper treated
        // same-path query state as navigation, popstate likewise);
        // drill cards stretched sparse rows into gaps; invalid
        // custom years via URL bypassed Apply-only validation.
        Assert.Contains("suppressHistoryCover", navJs);
        Assert.Contains("samePathQueryTraversal", navJs);
        Assert.Contains("whole-dashboard skeleton and scrolled", navJs);
        Assert.Contains("grid items-start gap-4 xl:grid-cols-3", section);
        Assert.Contains("Natural card heights", section);
        Assert.Contains("ValidateCustomTimeline", section);
        Assert.Contains("Custom years must be between 2000 and", section);
        Assert.Contains("Custom years must be between 2000 and", adminController);
        Assert.Contains("min=\"2000-01-01\"", section);
        Assert.Contains("AddYears(5)", section);
        Assert.Contains("AddYears(5)", adminController);
        Assert.Contains("Rapid A -> B -> A", navJs);
        Assert.Contains("Back only within the modelled app stack", navJs);
        Assert.Contains("url.search === window.location.search", navJs);
        Assert.Contains("Global-search suggestion buttons navigate programmatically", navJs);
        Assert.Contains("full\n        // path+query. A rejected sync does not consume", navJs);
        Assert.Contains("pendingTraversalUrl", navJs);
        Assert.Contains("browserEntryIndex", navJs);
        Assert.Contains("traversalDirection", navJs);
        Assert.Contains("accepted", navJs);
        Assert.Contains("_predictionSequence", back);
        Assert.Contains("EnqueueHistorySync", back);
        Assert.Contains("ProcessHistorySyncQueueAsync", back);
        Assert.Contains("context.IsNavigationIntercepted", back);
        Assert.Contains("bool Accepted = true", back);
        Assert.Contains("Pill title follows the navigation target", back);
        Assert.Contains("_navigationSequence", layout);
        Assert.Contains("_navigationSequence", dashboardLayout);
        Assert.Contains("intermediate rapid landing", layout);
        Assert.Contains("intermediate rapid landing", dashboardLayout);
        Assert.Contains("visible skeleton, not a blank sliver: guarantee a", navJs);
        Assert.Contains("Compact top padding on short overlays", navJs);
        Assert.Contains("Meaningful content only", app);
        Assert.Contains("text.length >= 4", app);
        Assert.Contains("[data-tni-back-pill],[data-tni-skeleton]", app);
        Assert.Contains("tniNavigation.replaceUrlState\", BuildQueueUrl()", hrClaims);
        // QA search terms: Aditya (name), AWS/Google (provider),
        // AB101 compact exam-code match, Users multi-word search and
        // verified=false = NOT(both) incl. mixed Admin state.
        Assert.Contains("ExamCode.Replace(\"-\", \"\").Contains(compact)", admin);
        Assert.Contains("!(u.EmailConfirmed && u.IsCompanyEmailVerified)", admin);
        Assert.Contains("!(user.EmailConfirmed && user.IsCompanyEmailVerified)", RepoFile("src", "TNI.API", "Controllers", "AdminIdentityController.cs"));
        // Transitions/settings/reports: no artificial shell blanking,
        // employee overlay covers stale page, compact skeleton,
        // settings defaults immediate + bounded parallel load, Reports
        // chart skeleton and counts kept on Back.
        Assert.Contains("private bool _shellTransition;", layout);
        Assert.Contains("private bool _shellTransition;", dashboardLayout);
        Assert.Contains("absolute inset-0 z-20", dashboardLayout);
        Assert.Contains("size-7", skeleton);
        Assert.Contains("Defaults render immediately", section);
        Assert.Contains("LoadSettingsAsync(sequence, ct)", section);
        Assert.Contains("CancellationTokenSource(TimeSpan.FromSeconds(20))", section);
        Assert.Contains("Loading report charts", section);
        Assert.DoesNotContain("_exportCounts = null", section);
        // QA: employee notifications include NULL-actor system events;
        // dashboard card is live, not hardcoded empty.
        var notificationsApi = RepoFile("src", "TNI.API", "Controllers", "NotificationsController.cs");
        Assert.Contains("e.ActorUserId == null || e.ActorUserId != userId", notificationsApi);
        Assert.Contains("NotificationState.Items.Take(3)", dashboard);
        Assert.Contains("NotificationState.Changed", dashboard);
        // QA: global/HR/Admin search terms match partial + multi-word
        // across provider/status/UUID; HR queue counts cannot blank
        // the loaded queue on error.
        Assert.Contains("Multi-word terms match token-by-token", admin);
        var hrApi2 = RepoFile("src", "TNI.API", "Controllers", "HrClaimsController.cs");
        Assert.Contains("Partial + multi-word matching", hrApi2);
        Assert.DoesNotContain("ApplicationNumber.ToLower() == normalizedTerm", hrApi2);
        Assert.Contains("tokens.All(token =>", dashboardLayout);
        // QA residuals: Identity alias active/title, employee footer
        // navigation double/stale active, blank Settings.
        Assert.Contains("Identity alias routes", layout);
        Assert.Contains("\"/admin/identity-access\"", layout);
        Assert.Contains("\"/admin/identity\" or \"/admin/identity-access\"", back);
        Assert.Contains("canonicalNavHref", navJs);
        Assert.Contains("Footer/logo/header/content links are not inside the sidebar", navJs);
        Assert.Contains("item.classList.remove('text-white')", navJs);
        Assert.Contains("shift the overlay up instead of", navJs);
        Assert.Contains("_settingsPrefixesKey", section);
        Assert.Contains("prefix-set", section);
        Assert.Contains("status counts are secondary", hrClaims);
        Assert.Contains("Go to dashboard", hrClaims);
        // b775071 frame-timing residuals: (1) section previous
        // frame — the JS overlay handed off on the layout busy
        // frame and its main-wide content signature counted the
        // pill title/skeleton label as a body swap, so the
        // layout clearing busy onto the previous section (Body
        // fragment identity changes on re-renders still wrapping
        // the previous page) painted uncovered. (2) Range Back
        // whole skeleton + scroll 0 — the breadcrumb pill click
        // always covered with an untargeted overlay, and
        // FocusOnNavigate focused #page-content on every
        // RouteData change incl. same-path query traversals.
        // (3) Invalid custom dates were presented as the applied
        // range in the timeline subtitle.
        Assert.Contains("tni-page-body", layout);
        Assert.Contains("tni-page-body", dashboardLayout);
        Assert.Contains("getElementById('tni-page-body')", navJs);
        Assert.Contains("Body only, never the whole main", navJs);
        Assert.Contains("function pageRendered(pathname, href)", navJs);
        Assert.Contains("pageRendered,", navJs);
        Assert.Contains("busyAtStart && renderedTarget && contentChanged", navJs);
        var routesFile = RepoFile("src", "TNI.Blazor", "Components", "Routes.razor");
        Assert.Contains("TniNavigationFocus", routesFile);
        Assert.DoesNotContain("FocusOnNavigate", routesFile);
        var navigationFocus = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNavigationFocus.razor");
        Assert.Contains("tniNavigation.pageRendered", navigationFocus);
        Assert.Contains("NOT proof the target page DOM rendered", navigationFocus);
        Assert.Contains("same-path", navJs);
        Assert.Contains("range Back whole skeleton, scroll 0", navJs);
        Assert.Contains("entryPath === window.location.pathname", navJs);
        Assert.Contains("never present invalid dates", section);
        Assert.Contains("ValidateCustomTimeline(_timelineFrom, _timelineTo, UserToday()) is null", section);
        // c4c816e QA vs UI PASS (timing): suggestion buttons had no
        // anchor click so highlight/document title stayed on the
        // previous section; pageRendered fired on RouteData render
        // (sibling of AuthorizeRouteView) and hid the overlay onto
        // the blank/layout skeleton with previous DOM underneath;
        // range browser Back cleared dashboard/timeline, collapsing
        // height (whole Loading, scroll clamped to 0); rapid final
        // Forward coalesced into one browser step and never
        // navigated; search suggestions showed raw concatenated
        // status enum text.
        Assert.Contains("function markNavigationTarget(pathname)", navJs);
        Assert.Contains("documentTitleForPath", navJs);
        Assert.Contains("if (target) markNavigationTarget(target);", navJs);
        Assert.Contains("NOT proof the target page DOM rendered", navJs);
        Assert.Contains("navSkeletonStartSignature", navJs);
        Assert.Contains("bodyHidden", navJs);
        Assert.Contains("pendingFocusPathname", navJs);
        Assert.Contains("function preserveScrollPosition(targetOverride", navJs);
        Assert.Contains("collapse clamp", navJs);
        Assert.Contains("sameDashboardRestore", section);
        Assert.Contains("LoadCoreAsync(sameDashboardRestore)", section);
        Assert.Contains("stale-while-revalidate under its local skeleton", section);
        Assert.Contains("function continuePendingTraversal()", navJs);
        Assert.Contains("pendingTraversalBrowserIndex", navJs);
        Assert.Contains("traversalInFlight", navJs);
        Assert.Contains("desired final index", navJs);
        Assert.Contains("StatusLabel(suggestion.Status, current.Equals(\"/admin/training-applications\"", layout);
        Assert.Contains("DocumentReviewRequired", layout);
        // 7adc56c QA residuals: (1) rapid final sidebar click lost
        // — every rapid click armed a watchdog, the first pushed
        // the intermediate page and the final watchdog gave up;
        // intermediate landings also scrolled the nav under the
        // final mousedown/mouseup. (2) Range browser Back whole
        // Loading + scroll 0 and (3) 7-day timeline stale under
        // the restored URL — manual pushState entries copied
        // history.state, so Back reloaded or landed with
        // Navigation.Uri stale; retained buckets also showed
        // through the translucent timeline overlay. (4) Search
        // counts stale — previous rows/total stayed visible for a
        // changed query, and Identity loads had no sequence guard
        // so an older response overwrote the newer count.
        // Skeleton itself is intended; only visible previous
        // content is the defect.
        Assert.Contains("latestNavClickId", navJs);
        Assert.Contains("Only the latest navigation click may be watchdog-recovered", navJs);
        Assert.Contains("lastNavPointerAt", navJs);
        Assert.Contains("Never scroll the", navJs);
        Assert.Contains("suppressNextHistoryCover", navJs);
        Assert.Contains("noteUrlStatePush", navJs);
        Assert.Contains("Blazor-owned", navJs);
        Assert.Contains("Navigation.NavigateTo(url, replace: !push)", section);
        Assert.Contains("LoadedKeyFor", section);
        Assert.Contains("Opaque overlay", section);
        Assert.DoesNotContain("bg-white/80\"><TniSkeleton Label=\"Loading timeline", section);
        Assert.Contains("ListQueryChanged", section);
        Assert.Contains("search counts stale", section);
        var pager = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminPager.razor");
        Assert.Contains("TotalKnown", pager);
        Assert.Contains("_loadSequence", identity);
        Assert.Contains("Only the newest load may apply", identity);
        Assert.Contains("Navigation.NavigateTo(url, replace: true)", identity);
        Assert.Contains("Same pathname, new query = in-page state restore", navJs);
        Assert.Contains("durationMs = 8000", navJs);
        // b1006dd UI/QA residuals: (1) rapid range click yielded
        // during URL sync with timeline null + loading false (blank,
        // no skeleton) and the superseded handler loaded from
        // mutated fields; (2) search/status counts stayed stale
        // through debounce + URL sync because _loading only turned
        // true inside the load; (3) Audit section rendered blank
        // white with no skeleton while _audit was null, and
        // mail/health/reports retained stale counts uncovered;
        // (4) range/drill height collapse clamped scroll to 0 and
        // popstate preserved the already-clamped position;
        // (5) typing an invalid custom year by keyboard never
        // fired @onchange, so Apply loaded the previous valid
        // dates while the input showed the typed year.
        Assert.Contains("Skeleton before the URL-sync await", section);
        Assert.Contains("A newer rapid click owns the timeline now", section);
        Assert.Contains("_timelineLoading = sameDashboardRestore && CanLoadTimeline", section);
        Assert.Contains("min-h-[17rem]", section);
        Assert.Contains("_listQueryPending", section);
        Assert.Contains("ListQueryPending", section);
        Assert.Contains("(status search counts)", section);
        Assert.Contains("RefreshExportCountsAsync", section);
        Assert.Contains("Updating counts…", section);
        Assert.Contains("Loading audit…", section);
        Assert.Contains("Loading notifications…", section);
        Assert.Contains("QueryPending", identity);
        Assert.Contains("scrollPositions", navJs);
        Assert.Contains("recordScrollPosition", navJs);
        Assert.Contains("preserveScrollPosition(scrollPositions.get", navJs);
        Assert.Contains("preserveScrollPosition,", navJs);
        Assert.Contains("PreserveTimelineScroll", section);
        Assert.Contains("samePathTarget", navJs);
        Assert.Contains("timeline-from-date", section);
        Assert.Contains("OnCustomTimelineDateInput", section);
        Assert.Contains("OnCustomTimelineKeyDownAsync", section);
        Assert.Contains("custom keyboard", section);
        Assert.Contains("inputValues", section);
        // def10aa QA residuals: (1) Claims free-text "Closed"
        // returned 0 against on-screen Approved — Closed /
        // Rejected — Closed because status search matched only
        // enum names; (2) Documents first load rendered transient
        // blank/zero ("0 matching documents") because a null
        // loaded-list key was not a changed query, and the shared
        // all-three-lists skeleton condition hid the skeleton
        // whenever another section's retained rows were non-empty.
        var adminClaimsController = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        var hrController = RepoFile("src", "TNI.API", "Controllers", "HrClaimsController.cs");
        var statusDisplay = RepoFile("src", "TNI.Domain", "Enums", "TniApplicationStatusDisplay.cs");
        Assert.Contains("MatchesSearchToken", adminClaimsController);
        Assert.Contains("MatchesSearchToken", hrController);
        Assert.Contains("Approved — Closed", statusDisplay);
        Assert.Contains("Rejected — Closed", statusDisplay);
        Assert.Contains("_loadedListKey is null", section);
        Assert.Contains("(transient blank/zero", section);
        Assert.Contains("(_loading && _documents.Count == 0)", section);
        Assert.DoesNotContain("_users.Count == 0 && _claims.Count == 0 && _documents.Count == 0", section);
        // b2b49c4 QA residuals: Documents "Closed" search never
        // matched claim status; bound stale search/date values
        // truncated rapid typing and reset manual date segments;
        // employee global suggestions matched only raw status;
        // a pre-mutation notification load from another layout
        // auto-changed the badge; HR Back during a load rendered
        // into the disposed page (blank + Rejoining).
        Assert.Contains("Documents \"Closed\" returned 0", adminClaimsController);
        Assert.Contains("documentTypes.Contains(x.d.DocumentType)", adminClaimsController);
        Assert.Contains("setElementValue", navJs);
        Assert.Contains("DOM-owned while typing", section);
        // 4302af3 QA residuals: initial-only rendered values (first
        // frame, no transient placeholder/blank custom FROM),
        // applied flag only when the element existed, manual
        // Claims date entry deferred to blur/Enter, and lowercase
        // aria-selected so JS Arrow+Enter finds the suggestion.
        Assert.Contains("value=\"@_searchInitial\"", section);
        Assert.Contains("value=\"@_timelineFromInitial\"", section);
        Assert.Contains("value=\"@_timelineToInitial\"", section);
        Assert.DoesNotContain("value=\"@_timelineFrom\"", section);
        Assert.DoesNotContain("value=\"@_timelineTo\"", section);
        Assert.Contains("InvokeAsync<bool>(\"tniNavigation.setElementValue\"", section);
        Assert.Contains("_fromKeyboardEditing", section);
        Assert.Contains("ApplyPendingDateFilterAsync", section);
        Assert.Contains("manual", section);
        Assert.Contains("GlobalStatusLabel(x.Status).Contains(token", dashboardLayout);
        Assert.Contains("Approved — Closed", dashboardLayout);
        Assert.Contains("value=\"@(_headerInitial", dashboardLayout);
        var adminLayout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("value=\"@_adminSearchInitial\"", adminLayout);
        Assert.Contains("aria-selected=\"@((index == _selectedSuggestion).ToString().ToLowerInvariant())\"", adminLayout);
        Assert.Contains("RestoreAdminSearchInitial", adminLayout);
        // Top global clear after Enter/click emptied the header but
        // left the applied Claims ?search= URL/result filtered:
        // clear must navigate (replace) to the Claims URL without
        // search so the section reloads unfiltered.
        Assert.Contains("AppliedClaimsUrlWithoutSearch", adminLayout);
        Assert.Contains("Navigation.NavigateTo(clearedUrl, replace: true)", adminLayout);
        // Magnifying-glass icon click only focused/reloaded
        // suggestions and never submitted: it must run the same
        // submit path as Enter (typed term or arrow-selected
        // suggestion) so the dropdown closes and Claims filters.
        Assert.Contains("@onclick=\"SearchAdmin\"", adminLayout);
        Assert.Contains("magnifying-glass icon is a submit control", adminLayout);
        Assert.DoesNotContain("ActivateAdminSearchAsync", adminLayout);
        // Applying a new global search built a bare ?search= URL
        // and dropped the Claims status/from/to filters already
        // applied: navigation must carry the current Claims
        // query (except old search/page) into the new search.
        Assert.Contains("TryClaimsQuery", adminLayout);
        Assert.Contains("existing Claims", adminLayout);
        Assert.Contains("status/from/to filters", adminLayout);
        // Typed Enter is owned by the JS capture handler and never
        // reaches that Blazor path: its anchor URL must preserve
        // the applied Claims filters the same way (the icon kept
        // status/from/to, Enter reset them), and the suggestions
        // must close immediately on Enter submit.
        Assert.Contains("Typed Enter never reaches the Blazor handler", navJs);
        Assert.Contains("url.searchParams.append(name, value)", navJs);
        Assert.Contains("key !== 'search' && key !== 'page'", navJs);
        Assert.DoesNotContain("base + '?search='", navJs);
        Assert.Contains("Close the suggestions immediately on Enter submit", navJs);
        Assert.Contains("listbox.style.display = 'none'", navJs);
        Assert.Contains("CloseAdminOverlays', true, false, false", navJs);
        var notificationCenter = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniNotificationCenter.razor");
        var notificationState = RepoFile("src", "TNI.Blazor", "Services", "Notifications", "NotificationCenterState.cs");
        Assert.Contains("State.MutationVersion", notificationCenter);
        Assert.Contains("public int MutationVersion", notificationState);
        Assert.Contains("Opening a notification must not auto-mark it read", notificationCenter);
        var hrDetails = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor");
        Assert.Contains("blank page + Rejoining", hrClaims);
        Assert.Contains("blank page + Rejoining", hrDetails);
        Assert.Contains("_detailsCancellation?.Cancel()", hrDetails);
        Assert.Contains("value=\"@_searchInitial\"", hrClaims);
    }

    [Fact]
    public void AdminTraining_PolicyBreadcrumbAndInputStyles_AreGuarded()
    {
        // AdminTraining authorizes with TniAdminOnly in the Blazor
        // shell, but only HrReviewerOrExactAdmin was registered
        // there: the router threw policy-not-found (HTTP 500).
        var program = RepoFile("src", "TNI.Blazor", "Program.cs");
        Assert.Contains("TniAdminPolicy.AuthorizationPolicy", program);
        Assert.Contains("ExactAdminRequirement", program);
        Assert.Contains("ExactAdminAuthorizationHandler", program);
        var handler = RepoFile("src", "TNI.Blazor", "Services", "Authentication", "HrAccessAuthorizationHandler.cs");
        Assert.Contains("TniAdminPolicy.IsExactAdmin(context.User)", handler);
        // Training routes had no breadcrumb title and fell through
        // to "Page Not Found" in the Back/Next pill.
        var back = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TniBackButton.razor");
        Assert.Contains("\"/admin/training-applications\" => \"Admin - Training Applications\"", back);
        Assert.Contains("\"/training-applications\" => \"Training Applications\"", back);
        Assert.Contains("\"/hr/training-applications\" => \"HR Training Review\"", back);
        Assert.Contains("New Training Application", back);
        Assert.Contains("Training Application Details", back);
        // Global .form-input/.form-label carry no border, width or
        // label styling, so training fields rendered borderless and
        // misaligned; they must use explicit bordered utilities.
        foreach (var page in new[]
        {
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationForm.razor"),
            RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationDetails.razor"),
            RepoFile("src", "TNI.Blazor", "Components", "Shared", "TrainingSearchBar.razor"),
        })
        {
            Assert.DoesNotContain("class=\"form-input", page);
            Assert.DoesNotContain("class=\"form-label", page);
            Assert.Contains("border border-slate-300", page);
        }
        // Submit awaited SMTP inline (30s SMTP = 30s client
        // timeout), so a slow mail server 502'd the submit after
        // AI analysis had saved; training mail must be queued.
        var controller = RepoFile("src", "TNI.API", "Controllers", "TrainingApplicationsController.cs");
        Assert.Contains("TrainingEmailDeliveryQueue", controller);
        Assert.DoesNotContain("SendClaimStatusEmailAsync", controller);
        var apiProgram = RepoFile("src", "TNI.API", "Program.cs");
        Assert.Contains("AddHostedService<TrainingEmailDeliveryWorker>()", apiProgram);
        // Sponsorship email field: shown on the form (signed-in
        // employee), in details, and in the sponsorship document.
        var form = RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationForm.razor");
        Assert.Contains("Sponsorship Email", form);
        Assert.Contains("_sponsorshipEmail", form);
        var details = RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationDetails.razor");
        Assert.Contains("Sponsorship Email", details);
        Assert.Contains("HR Copy Email", details);
        Assert.Contains("Sponsorship email:", controller);
        // Search Enter: local training searches run on Enter and
        // accept the ?search= landing from global-search Enter,
        // which stays in the Training module on training pages.
        var hrTraining = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrTrainingApplications.razor");
        Assert.Contains("<TrainingSearchBar", hrTraining);
        Assert.Contains("SupplyParameterFromQuery", hrTraining);
        var adminTraining = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "AdminTraining.razor");
        Assert.Contains("<TrainingSearchBar", adminTraining);
        Assert.Contains("SupplyParameterFromQuery", adminTraining);
        var dashboardLayout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "DashboardLayout.razor");
        Assert.Contains("/hr/training-applications", dashboardLayout);
        var adminLayout = RepoFile("src", "TNI.Blazor", "Components", "Layout", "AdminLayout.razor");
        Assert.Contains("data-global-search-target", adminLayout);
        // Approval email evidence: queued/sent/failed job logs must
        // carry JobId, To, CC and attachment name/bytes; previously
        // only the application number was logged, so the To/CC/PDF
        // could not be verified from the log.
        var worker = RepoFile("src", "TNI.API", "Infrastructure", "TrainingEmailDeliveryWorker.cs");
        Assert.Contains("Training email sent. JobId={JobId}", worker);
        Assert.Contains("To={To} Cc={Cc} AttachmentFileName={AttachmentFileName} AttachmentBytes={AttachmentBytes}", worker);
        Assert.Contains("Training email queued. JobId={JobId}", controller);
        Assert.Contains("Guid.NewGuid()", controller);
        // Approved training not found: HR page kept its InReview
        // default under an explicit ?search= landing, global
        // suggestions queried Claims on Training pages, and the API
        // search ignored sponsorship reference/employee/status.
        Assert.Contains("_statusExplicit", hrTraining);
        Assert.Contains("LoadTrainingGlobalResultsAsync", dashboardLayout);
        Assert.Contains("TrainingGlobalSearchService.HrAsync(term, null)", dashboardLayout);
        Assert.Contains("SponsorshipReference.Contains(t)", controller);
        Assert.Contains("matchedStatuses.Contains(x.Status)", controller);
        Assert.Contains("owners.GetValueOrDefault(x.EmployeeUserId)", controller);
        // Exact L&D sponsorship letter, email acknowledgement
        // activation, 60-day cancellation, AI reply detection, and
        // Admin signature restricted to sponsorship/claim approval.
        var letter = RepoFile("src", "TNI.Infrastructure", "Reports", "SponsorshipLetterPdfGenerator.cs");
        Assert.Contains("Learning & Development Sponsorship Letter", letter);
        Assert.Contains("acknowledge this Mail of Sponsorship", letter);
        Assert.Contains("Active only for 60 days from the date of issue", letter);
        Assert.Contains("minimum period of 06 months", letter);
        Assert.Contains("Active Sponsorship Letter must be submitted in the claim annexure file", letter);
        Assert.Contains("For YASH Technologies Pvt. Ltd.", letter);
        Assert.Contains("TNI-SPON-ACK:", controller);
        Assert.Contains("SponsorshipLifecycleWorker", apiProgram);
        var lifecycle = RepoFile("src", "TNI.API", "Infrastructure", "SponsorshipLifecycleWorker.cs");
        Assert.Contains("ISponsorshipAcknowledgementMailbox", lifecycle);
        Assert.Contains("ISponsorshipAcknowledgementClassifier", lifecycle);
        Assert.Contains("CancelExpiredSponsorship", lifecycle);
        var adminController = RepoFile("src", "TNI.API", "Controllers", "AdminController.cs");
        Assert.Contains("approval-signature", adminController);
        Assert.Contains("DetectSignatureImage", adminController);
        var branding = RepoFile("src", "TNI.Blazor", "Components", "Pages", "Admin", "AdminBranding.razor");
        Assert.Contains("AdminApprovalSignature", branding);
        var finalWorker = RepoFile("src", "TNI.Infrastructure", "Services", "Processing", "TniFinalDecisionWorker.cs");
        Assert.Contains("job.DecisionType == \"Approve\"", finalWorker);
        Assert.Contains("GetApprovalSignatureAsync", finalWorker);
        // SQLite test fixtures build the model with EnsureCreated, so
        // runtime configuration must not hard-code the SQL Server
        // varbinary(max) type (SQLite: near "max": syntax error).
        // byte[] still maps to varbinary(max) on SQL Server by
        // convention, matching the applied migration snapshot.
        var signatureConfig = RepoFile("src", "TNI.Infrastructure", "Persistence", "Configurations", "TrainingApplicationConfiguration.cs");
        Assert.DoesNotContain("varbinary(max)", signatureConfig);
        // QA small issues: clipped Training placeholder, stale Admin
        // command-centre cards, Reports audit actions missing the
        // signature actions, truncated employee suggestion status,
        // raw Training history labels, DEMO3 timeline punctuation /
        // raw field labels, HR sticky columns covering Claimed.
        var searchBar = RepoFile("src", "TNI.Blazor", "Components", "Shared", "TrainingSearchBar.razor");
        Assert.Contains("Search ID, reference or certification", searchBar);
        Assert.DoesNotContain("sponsorship reference, certification or employee", searchBar);
        var adminSection = RepoFile("src", "TNI.Blazor", "Components", "Admin", "AdminSection.razor");
        Assert.Contains("Training Applications\", \"Training requests, sponsorship acknowledgement and expiry\", \"/admin/training-applications\"", adminSection);
        Assert.Contains("support email and approval signature", adminSection);
        Assert.Contains("Upload Approval Signature", adminSection);
        Assert.Contains("Delete Approval Signature", adminSection);
        Assert.Contains("\"Approved\" when category == \"Training\" => \"Approved — Acknowledgement Pending\"", dashboardLayout);
        var trainingDetails = RepoFile("src", "TNI.Blazor", "Components", "Pages", "TrainingApplicationDetails.razor");
        Assert.Contains("ActorLabel(e.ActorRole)", trainingDetails);
        Assert.Contains("\"UnderReview\"=>\"Under Review\"", trainingDetails);
        Assert.Contains("Not provided", trainingDetails);
        var hrDetails = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaimDetails.razor");
        Assert.Contains("HumanizeRawFieldLabels", hrDetails);
        var hrClaims = RepoFile("src", "TNI.Blazor", "Components", "Pages", "HrClaims.razor");
        Assert.Contains("min-w-[91rem]", hrClaims);
        Assert.Contains("right-[8.5rem]", hrClaims);
    }
}
