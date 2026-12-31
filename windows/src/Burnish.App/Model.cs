using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.App
{
    /// <summary>Installs updates, and knows what is new in them.</summary>
    interface IUpdater
    {
        PackageDetails DetailsOf(CheckResult result);
        Task RunAsync(UpdateRun run, bool runInstallers, bool keep);
    }

    /// <summary>One version an app had, or has.</summary>
    sealed class PastUpdate
    {
        public AppItem App { get; set; }
        public PastVersion Of { get; set; }
        public string When { get; set; }
        public string Version { get; set; }
        public bool InUse { get; set; }
        public bool CanGoBack { get; set; }
        public string State => InUse ? "In use" : CanGoBack ? "" : "Can't go back";
        public string ButtonName => "Go back to " + Version;
    }

    /// <summary>One package the person can choose when Burnish isn't sure.</summary>
    sealed class Answer : Observable
    {
        bool chosen;
        public Package Package;
        public string Text { get; set; }
        public string More { get; set; }
        public bool Chosen { get => chosen; set => Set(ref chosen, value); }
    }

    sealed class Option
    {
        public string Text { get; set; }
        public object Value { get; set; }
    }

    /// <summary>One app as the window shows it.</summary>
    sealed class AppItem : Observable
    {
        readonly Model model;
        ImageSource icon, large;
        double? hue;
        int real;
        bool ticked, readingLarge;

        public AppItem(Model model, CheckResult result)
        {
            this.model = model;
            Result = result;
            ticked = !result.IsMajorUpgrade && !IsReadOnly; // one may cost money, the other Burnish can't install
            if (result.Status != Status.NeedsConfirmation) return;
            foreach (var p in result.Match.Candidates)
                Answers.Add(new Answer { Package = p, Text = p.Name, More = $"{p.Id}, newest version {p.LatestVersion}" });
            Answers.Add(new Answer { Text = Answers.Count == 1 ? "No" : "None of these", More = $"Leave {Name} alone and stop asking" });
            foreach (var a in Answers) a.PropertyChanged += (s, e) => Changed(nameof(HasAnswer));
            // Nothing is chosen for the person: a guess here would become an alert.
        }

        public CheckResult Result { get; }
        Offer Offer => Result.UsesOffer ? Result.Offer : null;
        /// <summary>Burnish knows about the update and leaves installing it to the person or the app.</summary>
        public bool IsReadOnly => Offer?.CanInstall == false;
        public InstalledApp App => Result.App;
        public Place Place => model.Choices.PlaceOf(Result);
        /// <summary>The catalogue's tidy name when Burnish is sure which app it is.</summary>
        public string Name => Result.Match.CanRaiseAlert && Result.Match.Package.Name.Length > 0 ? NameCleaner.Display(Result.Match.Package.Name) : App.Name;
        public string Version => App.Version ?? "";
        public string NewVersion => Result.NewVersion;
        public ImageSource Icon
        {
            get => icon;
            set { icon = value; hue = Icons.HueOf(value); HasIcon = true; Changed(); }
        }
        public bool HasIcon { get; private set; }
        /// <summary>Takes over from the check before: the pictures, the tick and an answer not saved yet.</summary>
        public void Continue(AppItem old)
        {
            icon = old.icon;
            hue = old.hue;
            // A new version may bring a new icon, which is then read again.
            if (App.IconPath == old.App.IconPath && App.IconIndex == old.App.IconIndex && App.ProgramPath == old.App.ProgramPath && Version == old.Version)
            {
                HasIcon = old.HasIcon;
                large = old.large;
                real = old.real;
            }
            if (NewVersion == old.NewVersion)
            {
                ticked = old.ticked;
                Released = old.Released;
                Notes = old.Notes;
                NotesAddress = old.NotesAddress;
                HasDetails = old.HasDetails;
            }
            if (old.Answers.FirstOrDefault(a => a.Chosen) is Answer chosen && Answers.FirstOrDefault(a => a.Package?.Id == chosen.Package?.Id) is Answer same) same.Chosen = true;
        }
        public bool HasDetails { get; private set; }
        /// <summary>What the catalogue says about the new version: its date and what changed.</summary>
        public void Use(PackageDetails details)
        {
            HasDetails = true;
            if (details == null) return;
            if (details.Released is DateTime day) Released = day.ToString(day.Year == DateTime.Now.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.InvariantCulture);
            Notes = details.Notes;
            NotesAddress = details.NotesPage;
            Changed();
        }
        public void DropLargeIcon() { large = null; readingLarge = false; }

        /// <summary>The icon for the big box. It is read when first shown, as few apps ever are.</summary>
        public ImageSource LargeIcon
        {
            get
            {
                if (large == null && !readingLarge && App.IconPath + App.ProgramPath != "")
                {
                    readingLarge = true;
                    Task.Run(() => { large = Icons.LargeFor(App, out real); Changed(); });
                }
                return large ?? icon;
            }
        }
        /// <summary>A small picture stays small: stretched to full size it would be a blur.</summary>
        public double LargeSize => large == null || real >= 72 ? 72 : 48;
        /// <summary>For the pictures: one drawing for both sizes.</summary>
        public void UsePicture(ImageSource picture) { large = picture; real = 256; Icon = picture; }

        public Brush Box => Theme.Box(hue);
        public bool Ticked { get => ticked; set { if (ticked == value) return; Set(ref ticked, value); model.TicksChanged(); } }

        // What only some updates have; the window leaves out what is missing.
        public string Released { get; set; }
        public int Megabytes { get; set; }
        public List<string> Notes { get; set; } = new List<string>();
        public string NotesAddress { get; set; }
        public List<PastUpdate> Past { get; private set; } = new List<PastUpdate>();
        public bool HasWayBack => Past.Any(p => p.CanGoBack);
        /// <summary>What was here before, newest first. Versions ahead of this one are left out: those are updates.</summary>
        public void Use(List<PastVersion> versions, Func<string, bool> isKept)
        {
            Past = versions.Select(v => new PastUpdate
            {
                App = this, Of = v, Version = v.Version, When = v.Since == null ? "Before Burnish" : Day(v.Since.Value.ToLocalTime()),
                InUse = UpdateComparator.Compare(Version, v.Version) == Verdict.Same, CanGoBack = v.WayBack(App, isKept) != null,
            }).Where(p => p.InUse || UpdateComparator.IsNewer(UpdateComparator.Compare(p.Version, Version))).ToList();
            if (Past.All(p => p.InUse)) Past.Clear(); // nothing past about it
        }

        static string Day(DateTime when)
        {
            int days = (DateTime.Today - when.Date).Days;
            return days == 0 ? "Today" : days == 1 ? "Yesterday" : when.ToString(when.Year == DateTime.Now.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.InvariantCulture);
        }
        public string SkippedOn { get; set; }

        public string OldVersion => Version.Length > 0 ? Version : "Unknown version";
        public Model Model => model;

        // ---- The tabs ----
        Tab Tab => model.Tab == Tab.Checks && Marks.Count == 0 || model.Tab == Tab.History && Past.Count == 0 ? Tab.Overview : model.Tab;
        // A tab is only ever picked; picking one clears the others.
        void Pick(Tab tab, bool picked) { if (picked && Tab != tab) { model.Tab = tab; Changed(); } }
        public bool IsOverview { get => Tab == Tab.Overview; set => Pick(Tab.Overview, value); }
        public bool IsChecks { get => Tab == Tab.Checks; set => Pick(Tab.Checks, value); }
        public bool IsDetails { get => Tab == Tab.Details; set => Pick(Tab.Details, value); }
        public bool IsHistory { get => Tab == Tab.History; set => Pick(Tab.History, value); }

        // ---- What can be done ----
        public bool IsWaiting => Place == Place.Update;
        public bool IsSkipped => Place == Place.Skipped;
        public bool IsUpToDate => Place == Place.UpToDate;
        public bool CanUpdate => IsWaiting && !IsReadOnly;
        public string UpdateName => "Update " + Name;
        public string Location => !string.IsNullOrEmpty(App.Folder) ? App.Folder : string.IsNullOrEmpty(App.ProgramPath) ? "" : System.IO.Path.GetDirectoryName(App.ProgramPath) ?? "";
        public bool ShowsFolder => !IsWaiting && !IsSkipped && Location.Length > 0;

        // ---- Overview ----
        public bool HasTwoVersions => IsWaiting || IsSkipped;
        public string StateLine => HasTwoVersions ? OldVersion : IsUpToDate ? "Up to date" : OldVersion;
        public string VersionsLine => HasTwoVersions ? $"{OldVersion} \u2192 {NewVersion}" : OldVersion;
        string SourceName => Offer != null ? (Offer.Kind == OfferKind.GitHub ? "GitHub" : Offer.Kind == OfferKind.Community ? "Burnish's community list" : "The app's own feed")
            : Result.Match.CanRaiseAlert ? "Microsoft's catalogue" : null;
        /// <summary>The quiet line: "Released 29 December, 84 MB, Microsoft's catalogue".</summary>
        public string Underline
        {
            get
            {
                if (IsSkipped) return IsMuted ? "You asked never to be told about its updates" : "You skipped this version" + (SkippedOn == null ? "" : " on " + SkippedOn);
                if (!IsWaiting && !IsUpToDate) return StateText;
                return string.Join(" \u00b7 ", new[] { IsUpToDate && Version.Length > 0 ? Version : null, IsWaiting && Released != null ? "Released " + Released : null, IsWaiting && Megabytes > 0 ? Megabytes + " MB" : null, SourceName }.Where(t => t != null));
            }
        }
        public bool ShowsNotes => HasTwoVersions && (Notes.Count > 0 || !string.IsNullOrEmpty(NotesAddress) || HasDetails);
        public string LastUpdate => HasTwoVersions || Past.Count < 2 || !Past[0].InUse || Past[0].Of.Since == null ? ""
            : $"From {Past[1].Version} to {Past[0].Version}, {(Past[0].When == "Today" || Past[0].When == "Yesterday" ? Past[0].When.ToLowerInvariant() : "on " + Past[0].When)}.";
        /// <summary>What the person should know and no other line says.</summary>
        public string Remark => IsSkipped ? NextText : !IsWaiting ? "" : IsReadOnly ? SourceText : Result.IsMajorUpgrade ? "This is a major upgrade, which may cost money. Burnish leaves it unticked." : "";
        string SourceText => Offer == null ? $"Microsoft's app catalogue lists it as {Result.Match.Package?.Id}. {Result.Match.Reason.TrimEnd('.')}."
            : Offer.Kind == OfferKind.OwnFeed ? $"The app's own update feed, at {Source.Of(Offer.KnownAddress)}."
            : Offer.Kind == OfferKind.GitHub ? $"Its newest release at {Source.Of(Offer.KnownAddress)}, which Microsoft's app catalogue doesn't list yet."
            : Offer.Kind == OfferKind.UpdatesItself ? "The app's own update feed. It updates itself, with a check only it can do: open it to get this version."
            : $"Its releases at {Source.Of(Offer.KnownAddress)}, from Burnish's community list. Burnish doesn't install from there.";

        // ---- Checks ----
        /// <summary>What to mind first, then what is known, then what is checked once the file is here.</summary>
        public List<Mark> Marks
        {
            get
            {
                var marks = new List<Mark>();
                if (SourceName == null || !(HasTwoVersions || IsUpToDate)) return marks;
                if (HasTwoVersions && Result.IsMajorUpgrade) marks.Add(new Mark(MarkKind.Mind, "Major upgrade", "It may cost money, so Burnish leaves it unticked."));
                if (HasTwoVersions && IsReadOnly) marks.Add(new Mark(MarkKind.Mind, "Not installed by Burnish", Offer.Kind == OfferKind.UpdatesItself ? "The app updates itself: open it to get this version." : "Burnish only tells you about this one."));
                marks.Add(new Mark(MarkKind.Known, SourceName, SourceText));
                marks.Add(HasTwoVersions ? new Mark(MarkKind.Known, "Newer than yours", VersionsLine) : new Mark(MarkKind.Known, "Nothing newer", $"{OldVersion} is the newest one listed."));
                if (!HasTwoVersions || IsReadOnly) return marks;
                marks.Add(new Mark(MarkKind.Later, "Matches the published checksum", "So nobody changed the file on its way here."));
                marks.Add(new Mark(MarkKind.Later, "Signature compared with yours", "If your copy is signed, the new one has to be signed by the same company."));
                marks.Add(new Mark(MarkKind.Later, "Scanned for viruses", "By the virus protection on this PC."));
                return marks;
            }
        }
        public List<Mark> KnownMarks => Marks.Where(m => m.Kind != MarkKind.Later).ToList();
        public List<Mark> LaterMarks => Marks.Where(m => m.Kind == MarkKind.Later).ToList();
        public List<Mark> TopMarks => Marks.Take(4).ToList();
        public bool ShowsTopMarks => IsOverview && Marks.Count > 0;
        public string SeeAll => Marks.Count > 4 ? "See all " + Marks.Count : "See more";

        // ---- Details ----
        public List<KeyValuePair<string, string>> Facts
        {
            get
            {
                var facts = new List<KeyValuePair<string, string>>();
                void Add(string name, string value) { if (!string.IsNullOrWhiteSpace(value)) facts.Add(new KeyValuePair<string, string>(name, value)); }
                Add("Installed", OldVersion);
                if (HasTwoVersions) Add("Latest", NewVersion);
                if (HasTwoVersions) Add("Released", Released);
                Add("Status", Place == Place.Update ? "Update available" : Place == Place.Skipped ? "Skipped" : Place == Place.UpToDate ? "Up to date" : Place == Place.Question ? "Needs an answer" : "Can't be checked");
                Add("Source", SourceName);
                Add("Publisher", App.Publisher);
                Add("Installed for", App.ForEveryone ? "Everyone on this PC" : "Just you");
                Add("Made for", App.Chip == "arm64" ? "ARM" : App.Chip == "x64" ? "64-bit" : App.Chip == "x86" ? "32-bit" : "");
                if (Result.Match.CanRaiseAlert) Add("In the catalogue as", Result.Match.Package.Id);
                return facts;
            }
        }

        // Skipped
        public bool IsMuted => model.Choices.PolicyOf(Result) == Policy.Never;
        public string NextText => IsMuted ? $"Burnish stays quiet about every update to {Name} until you bring it back."
            : $"Burnish stays quiet about {NewVersion}. When something newer comes out, it shows up in Updates again.";

        // Questions
        public List<Answer> Answers { get; } = new List<Answer>();
        public bool HasAnswer => Answers.Any(a => a.Chosen);
        public string Question => Answers.Count == 2 ? $"Is this {Answers[0].Text}?" : $"Which {Name} is this?";
        public string QuestionShort => Answers.Count == 2 ? "Is this the right app?" : "Which one is it?";
        public string QuestionLine => $"You have {Version}. " + (Answers.Count == 2 ? "Burnish found one app that could be it." : $"{Answers.Count - 1} apps fit it.");

        // Installed
        public string StateText
        {
            get
            {
                switch (Place)
                {
                    case Place.UpToDate: return "Up to date.";
                    case Place.Update: return NewVersion + " is available.";
                    case Place.Skipped: return NewVersion + " is skipped.";
                    case Place.Question: return "Burnish has a question about it.";
                    default: return Result.Reason.TrimEnd('.') + ".";
                }
            }
        }
        public bool CanHaveUpdates => Place != Place.CantCheck && Place != Place.Question;
        public string PolicyLine => "Just for " + Name;
        public Policy Policy { get => model.Choices.PolicyOf(Result); set => model.SetPolicy(this, value); }
        public bool WasAnswered => model.Choices.WasAnswered(App);

        // The row in each list
        public string Label
        {
            get
            {
                if (model.Page != Page.Installed) return "";
                if (App.Kind == InstallKind.StoreApp) return "Store";
                switch (Place)
                {
                    case Place.Update: return "Update";
                    case Place.Question: return "Question";
                    case Place.Skipped: return "Skipped";
                    case Place.CantCheck: return "Can't check";
                    default: return "";
                }
            }
        }
        public string RowLine => model.Page == Page.Installed ? Version : model.Page == Page.Questions ? QuestionShort : NewVersion;

        public void Refresh() => Changed();
    }

    /// <summary>One thing Burnish knows, or checks, about an update.</summary>
    sealed class Mark
    {
        public Mark(MarkKind kind, string text, string more) { Kind = kind; Text = text; More = more; }
        public MarkKind Kind { get; }
        public string Text { get; }
        public string More { get; }
    }

    /// <summary>The tabs inside an app's box. The picked one stays from app to app.</summary>
    enum Tab { Overview, Checks, Details, History }

    enum Stage { Waiting, Downloading, Checking, Asking, Installing, Updated, Refused, Skipped }

    /// <summary>One app's way through an update.</summary>
    sealed class RunItem : Observable
    {
        Stage stage;
        double part;
        string problem = "";

        public RunItem(AppItem app, PastVersion back = null)
        {
            App = app;
            Back = back;
        }
        public AppItem App { get; }
        /// <summary>The earlier version to put back, or null for an update.</summary>
        public PastVersion Back { get; }
        public string Target => Back?.Version ?? App.NewVersion;
        public string No => Back == null ? "Leave it out" : "Keep " + App.OldVersion;
        public string Name => App.Name;
        public string From { get; set; } = "";
        public string Signer { get; set; }
        public Stage Stage { get => stage; set { stage = value; Changed(); } }
        /// <summary>How much is downloaded, from 0 to 1.</summary>
        public double Part { get => part; set { part = value; Changed(); } }
        /// <summary>Why it was refused, in plain words.</summary>
        public string Problem { get => problem; set { problem = value; Changed(); } }

        // What only the person can answer
        TaskCompletionSource<bool> answer;
        public string Yes { get; private set; }
        public bool IsAsking => stage == Stage.Asking;
        public void Ask(string question, string yes, TaskCompletionSource<bool> waiting)
        {
            answer = waiting;
            problem = question;
            Yes = yes;
            Stage = Stage.Asking;
        }
        public void Answer(bool yes)
        {
            if (stage != Stage.Asking) return;
            problem = "";
            Stage = Stage.Checking;
            answer.TrySetResult(yes);
        }

        /// <summary>The app's own page, for updating it by hand.</summary>
        public string Page { get; private set; } = "";
        public bool HasPage => stage == Stage.Refused && Page.Length > 0;
        public void End(Stage end, string why, string page)
        {
            problem = why;
            Page = page;
            Stage = end;
        }

        public bool IsDone => stage == Stage.Updated;
        public bool IsMoving => stage < Stage.Updated && stage != Stage.Asking;
        public string ProblemTitle => stage == Stage.Asking ? (Back == null || Yes != "Go back" ? "Burnish needs an answer" : $"Go back to {Target}?") : Result;
        public string ProblemText => problem.Length == 0 ? "" : problem.TrimEnd('.') + ".";
        string Size => App.Megabytes > 0 ? $"{(int)(part * App.Megabytes)} of {App.Megabytes} MB" : $"{(int)(part * 100)}%";
        public string Line => stage == Stage.Waiting ? "Waiting" : stage == Stage.Downloading ? "Downloading" : stage == Stage.Checking ? "Checking" : stage == Stage.Asking ? "Needs an answer"
            : stage == Stage.Installing ? "Installing" : Result;
        string Result => stage == Stage.Updated ? (Back == null ? "Updated" : "Went back") : stage == Stage.Skipped ? (Back == null ? "Left out" : "Left as it was") : Back == null ? "Not updated" : "Didn't go back";
        public string Where => From.Length > 0 ? "From " + From : "";
        public string Label => stage == Stage.Downloading ? $"{(int)(part * 100)}%" : "";
        public void Refresh() => Changed();
        public string SizeLine => stage < Stage.Downloading ? "" : Size;
        public List<Step> Steps => new List<Step>
        {
            new Step("Download", stage, Stage.Downloading),
            new Step("Check nobody changed the file", stage, Stage.Checking),
            new Step(Signer == null ? "Check where it comes from" : "Check it is signed by " + Signer, stage, Stage.Checking),
            new Step("Install " + Target, stage, Stage.Installing),
        };
    }

    sealed class Step
    {
        public Step(string text, Stage now, Stage own)
        {
            Text = text;
            IsDone = now == Stage.Updated || (now > own && now < Stage.Updated);
            IsNow = now == own;
            When = IsDone ? "Done" : IsNow ? "Now" : "";
        }
        public string Text { get; }
        public string When { get; }
        public bool IsDone { get; }
        public bool IsNow { get; }
        public bool IsLater => !IsDone && !IsNow;
    }

    /// <summary>Everything being updated at the moment.</summary>
    sealed class UpdateRun : Observable
    {
        RunItem selected;
        bool stopping, over;

        public UpdateRun(IEnumerable<RunItem> items)
        {
            Items = items.ToList();
            foreach (var item in Items) item.PropertyChanged += (s, e) => { Changed(nameof(Summary)); Changed(nameof(Overall)); };
            selected = Items.FirstOrDefault();
        }
        public List<RunItem> Items { get; }
        public RunItem Selected { get => selected; set => Set(ref selected, value); }
        /// <summary>The person asked to stop once the app being updated is finished.</summary>
        public bool Stopping { get => stopping; set { Set(ref stopping, value); Changed(nameof(CanStop)); } }
        public bool CanStop => !stopping && !over;
        /// <summary>Finishes the app being updated and leaves out the rest, also the ones waiting for an answer.</summary>
        public void Stop()
        {
            Stopping = true;
            foreach (var item in Items) item.Answer(false);
        }
        /// <summary>Everything is done, and the page stays until the person has seen what wasn't.</summary>
        public bool IsOver { get => over; set { over = value; Changed(); } }
        public bool AllWell => Items.All(i => i.IsDone && i.ProblemText.Length == 0);
        /// <summary>Raised when an app needs an answer.</summary>
        public event Action<RunItem> Wondering;
        public void Wonder(RunItem item) => Wondering?.Invoke(item);
        bool IsBack => Items.Count == 1 && Items[0].Back != null;
        public string Summary => IsBack ? (over ? Items[0].Line : "Going back") : $"{Items.Count(i => i.IsDone)} of {Items.Count} " + (over ? "updated" : "done");
        public string More => !over ? "You can keep working" : Items.All(i => i.IsDone) ? "Restart to finish" : IsBack ? "The reason is on the right" : Items.Count(i => !i.IsDone) == 1 ? "1 left as it was" : Items.Count(i => !i.IsDone) + " left as they were";
        public double Overall => Items.Count == 0 ? 0 : Items.Sum(i => i.Stage >= Stage.Updated ? 1 : i.Part * 0.8) / Items.Count;
    }

    enum Page { Updates, Installed, Questions, Skipped, Settings }

    /// <summary>What the window and the pop-up show. Lives on the window's thread.</summary>
    sealed class Model : Observable
    {
        readonly string choicesPath;
        List<AppItem> all = new List<AppItem>();
        List<CheckResult> found = new List<CheckResult>(); // as the check left it, before the person's answers
        Page page;
        bool checking, isOld;
        string problem = "", search = "";
        DateTime? checkedAt, triedAt;
        AppItem update, installed, question, skipped;
        UpdateRun run;

        /// <param name="path">Where choices are saved; null keeps them in memory.</param>
        public Model(Choices choices, string path)
        {
            Choices = choices;
            choicesPath = path;
            Settings = new SettingsModel(this);
            CheckAgain = new Do(() => _ = CheckAsync());
            UpdateTicked = new Do(() => StartUpdate(Updates.Where(u => u.Ticked)));
            UpdateOne = new Do(o => { if (o is AppItem item) StartUpdate(new[] { item }); });
            GoBack = new Do(o => { if (o is PastUpdate past && past.CanGoBack) Start(new[] { new RunItem(past.App, past.Of) }); });
            Skip = new Do(o => { if (o is AppItem item) { Choices.Skip(item.Result); SaveAndRefresh(); } });
            BringBack = new Do(o => { if (o is AppItem item) { Choices.BringBack(item.Result); SaveAndRefresh(); } });
            SaveAnswer = new Do(KeepAnswer);
            AskAgain = new Do(o => { if (o is AppItem item) { Choices.AskAgain(item.App); Save(); ShowFound(); } });
            StopRun = new Do(() => Run?.Stop());
            CloseRun = new Do(() => Run = null);
            SayYes = new Do(() => Run?.Selected?.Answer(true));
            SayNo = new Do(() => Run?.Selected?.Answer(false));
        }

        public Choices Choices { get; }
        public SettingsModel Settings { get; }
        public IUpdater Updater { get; set; }
        /// <summary>Asks the first-update question. True when it was answered.</summary>
        public Func<bool> AskHowToInstall { get; set; } = () => false;
        /// <summary>Raised with the updates worth a notification.</summary>
        public event Action<List<AppItem>> News;
        /// <summary>Raised with a title and a line when an update needs the person or has ended.</summary>
        public event Action<string, string> Told;

        public Do CheckAgain { get; }
        public Do UpdateTicked { get; }
        public Do UpdateOne { get; }
        public Do GoBack { get; }
        public Do Skip { get; }
        public Do BringBack { get; }
        public Do SaveAnswer { get; }
        public Do AskAgain { get; }
        public Do StopRun { get; }
        public Do CloseRun { get; }
        public Do SayYes { get; }
        public Do SayNo { get; }

        public Page Page { get => page; set { page = value; foreach (var a in all) a.Refresh(); Changed(); } }

        // ---- The lists ----
        public List<AppItem> Updates { get; private set; } = new List<AppItem>();
        public List<AppItem> Installed { get; private set; } = new List<AppItem>();
        public List<AppItem> Questions { get; private set; } = new List<AppItem>();
        public List<AppItem> Skipped { get; private set; } = new List<AppItem>();
        public AppItem Update { get => update; set { if (value != null || Updates.Count == 0) Set(ref update, value); } }
        public AppItem InstalledApp { get => installed; set { if (value != null || Installed.Count == 0) Set(ref installed, value); } }
        public AppItem Question { get => question; set { if (value != null || Questions.Count == 0) Set(ref question, value); } }
        public AppItem SkippedApp { get => skipped; set { if (value != null || Skipped.Count == 0) Set(ref skipped, value); } }
        public string SearchHint => $"Search {all.Count} apps";
        public string Search
        {
            get => search;
            set { search = value ?? ""; FilterInstalled(); Changed(nameof(Search)); Changed(nameof(Installed)); Changed(nameof(InstalledApp)); Changed(nameof(NoneTitle)); Changed(nameof(NoneText)); }
        }

        void FilterInstalled()
        {
            Installed = all.Where(a => a.Name.IndexOf(search.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            InstalledApp = Keep(Installed, InstalledApp);
        }

        // ---- The words ----
        public bool IsChecking { get => checking; private set { checking = value; Changed(); } }
        bool IsBusy => run != null && !run.IsOver;
        public bool CanCheck => !checking && !IsBusy;
        public string CheckedText => checking ? "Checking now…" : checkedAt == null ? (problem.Length > 0 ? "The last check didn't finish" : "Not checked yet") : "Checked " + Ago(DateTime.UtcNow - checkedAt.Value);
        public string Problem { get => problem; private set { problem = value; Changed(); } }
        public string PopupTitle => IsBusy ? run.Summary : Updates.Count > 0 ? Count(Updates.Count, "update") : checking ? "Checking" : checkedAt == null ? "Burnish" : "Everything is up to date";
        public string EmptyTitle => checking ? "Looking for updates" : checkedAt == null ? "Not checked yet" : "Everything is up to date";
        public string EmptyText => problem.Length > 0 ? problem : checking ? "This takes a few seconds." : checkedAt == null ? "Press Check again to look for updates."
            : all.Any(a => a.Place == Place.CantCheck) ? $"{Count(all.Count(a => a.Place == Place.CantCheck), "app")} can't be checked. Installed shows which." : "Burnish will tell you when something new comes out.";
        public string NoneTitle => search.Trim().Length > 0 ? "No app by that name" : checking ? "Looking for apps" : EmptyTitle;
        public string NoneText => search.Trim().Length > 0 ? "Try fewer letters." : EmptyText;
        public bool CanInstall => Updater != null && !IsBusy;
        int TickedCount => Updates.Count(u => u.Ticked);
        public bool CanUpdateTicked => CanInstall && TickedCount > 0;
        public string UpdateButton => TickedCount == 0 || Updates.Count == 1 ? "Update" : TickedCount == Updates.Count ? "Update all" : "Update " + TickedCount;
        public string TickedText => Updates.Count == 0 ? (checking ? "Looking for updates" : "Nothing to update") : TickedCount == 0 ? "Nothing selected" : TickedCount + " selected";
        /// <summary>The size when it's known, and otherwise how fresh the list is.</summary>
        public string TickedMore
        {
            get
            {
                int size = Updates.Where(u => u.Ticked).Sum(u => u.Megabytes);
                return size > 0 ? size + " MB" : CheckedText;
            }
        }
        public string UpToDateText => all.Count(a => a.Place == Place.UpToDate) + " up to date";
        public string InstalledShort => Updates.Count + Questions.Count == 0 ? CheckedText
            : string.Join(", ", new[] { Count(Updates.Count, "update"), Questions.Count > 0 ? Count(Questions.Count, "question") : null }.Where(t => t != null));
        public string InstalledSummary
        {
            get
            {
                var parts = new List<string>();
                if (Updates.Count > 0) parts.Add(Count(Updates.Count, "update"));
                if (Questions.Count > 0) parts.Add(Count(Questions.Count, "question"));
                if (Skipped.Count > 0) parts.Add(Skipped.Count + " skipped");
                int cant = all.Count(a => a.Place == Place.CantCheck);
                if (cant > 0) parts.Add(cant + " can't be checked");
                return string.Join(", ", parts);
            }
        }
        /// <summary>The first few updates, for the pop-up.</summary>
        public List<AppItem> TopUpdates { get; private set; } = new List<AppItem>();
        public string MoreText => Updates.Count > 6 ? $"And {Updates.Count - 6} more in Burnish" : "";

        static string Count(int n, string what) => n + " " + what + (n == 1 ? "" : "s");
        static string Ago(TimeSpan t) => t.TotalMinutes < 1 ? "just now" : t.TotalMinutes < 60 ? Count((int)t.TotalMinutes, "minute") + " ago"
            : t.TotalHours < 24 ? Count((int)t.TotalHours, "hour") + " ago" : Count((int)t.TotalDays, "day") + " ago";

        /// <summary>Called when a tick changes and as time passes.</summary>
        public void TicksChanged()
        {
            foreach (var name in new[] { nameof(CanUpdateTicked), nameof(UpdateButton), nameof(TickedText), nameof(TickedMore) }) Changed(name);
        }
        public void TimePassed() { foreach (var name in new[] { nameof(CheckedText), nameof(TickedMore), nameof(InstalledShort) }) Changed(name); }
        public void DropLargeIcons() => all.ForEach(a => a.DropLargeIcon());
        /// <summary>The colours changed, and each app's tint with them.</summary>
        public void Repaint()
        {
            foreach (var a in all) a.Refresh();
            if (run != null) foreach (var i in run.Items) i.Refresh();
        }

        // ---- Checking ----
        public async Task CheckAsync()
        {
            if (!CanCheck) return;
            problem = "";
            triedAt = DateTime.UtcNow;
            IsChecking = true;
            List<string> notes = null;
            try
            {
                var report = await Task.Run(() => Checker.Run(Choices.CommunityFixes));
                notes = report.Notes;
                isOld = report.IsOld;
                found = report.Results;
                checkedAt = DateTime.UtcNow;
                ShowFound();
                var news = Choices.TakeNews(Updates.Select(u => u.Result), DateTime.UtcNow);
                if (news.Count > 0)
                {
                    Save();
                    News?.Invoke(Updates.Where(u => news.Contains(u.Result)).ToList());
                }
            }
            // A check can fail for many outside reasons (no network, a broken download). Say so and carry on.
            catch (Exception e)
            {
                problem = "The check didn't finish: " + e.Message;
            }
            finally
            {
                if (problem.Length == 0 && notes != null) problem = string.Join(" ", notes);
                IsChecking = false;
            }
        }

        /// <summary>A check that failed, or had only an old catalogue, is tried again after an hour, not every minute.</summary>
        public bool IsCheckDue => CanCheck && Choices.IsCheckDue(isOld ? null : checkedAt, DateTime.UtcNow)
            && (triedAt == null || DateTime.UtcNow < triedAt || DateTime.UtcNow - triedAt >= TimeSpan.FromHours(1));

        /// <summary>Shows what the last check found, with the person's answers put in. Quick, so it needs no new check.</summary>
        void ShowFound()
        {
            var items = Choices.Apply(found).Where(r => !r.IsTool).Select(r => new AppItem(this, r)).ToList();
            var history = Past.Read();
            foreach (var item in items) item.Use(history.Of(item.Result), Past.IsKept);
            foreach (var item in items)
                if (Same(all, item) is AppItem old) item.Continue(old);
            Show(items, checkedAt ?? DateTime.UtcNow);
            Task.Run(() =>
            {
                foreach (var item in items) if (!item.HasIcon) item.Icon = Icons.For(item.App);
                foreach (var item in items) if (!item.HasDetails && item.NewVersion != null) Look(item);
                Past.Tidy();
                Memory.GiveBack();
            });
        }

        void Look(AppItem item)
        {
            try { item.Use(Updater?.DetailsOf(item.Result)); }
            // Only the notes and the date are missing then. The update itself asks again.
            catch (Exception) { }
        }

        public void Show(IEnumerable<AppItem> items, DateTime when)
        {
            checkedAt = when;
            all = items.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            Sort();
        }

        void Sort()
        {
            List<AppItem> In(Place place) => all.Where(a => a.Place == place).ToList();
            Updates = In(Place.Update);
            Questions = In(Place.Question);
            Skipped = In(Place.Skipped);
            TopUpdates = Updates.Take(6).ToList();
            update = Keep(Updates, update);
            question = Keep(Questions, question);
            skipped = Keep(Skipped, skipped);
            FilterInstalled();
            foreach (var a in all) a.Refresh();
            Changed();
            SelectAgain();
        }

        /// <summary>A list that gets new rows drops its selection and says so here. This puts it back.</summary>
        void SelectAgain()
        {
            foreach (var name in new[] { nameof(Update), nameof(InstalledApp), nameof(Question), nameof(SkippedApp) }) Changed(name);
        }

        /// <summary>The same app stays selected after a new check; otherwise the first one is.</summary>
        static AppItem Keep(List<AppItem> list, AppItem was) => (was == null ? null : Same(list, was)) ?? list.FirstOrDefault();

        /// <summary>An app in a newer list. Its code in Windows' list settles it, unless an update changed that.</summary>
        static AppItem Same(List<AppItem> list, AppItem was) => list.Contains(was) ? was
            : list.FirstOrDefault(a => a.App.Name == was.App.Name && a.App.ProductCode == was.App.ProductCode && a.App.FamilyName == was.App.FamilyName)
            ?? list.FirstOrDefault(a => Choices.KeyOf(a.Result) == Choices.KeyOf(was.Result));

        // ---- The person's choices ----
        public void SetPolicy(AppItem item, Policy policy)
        {
            if (Choices.PolicyOf(item.Result) == policy) return;
            Choices.SetPolicy(item.Result, policy);
            SaveAndRefresh();
        }

        void KeepAnswer()
        {
            var answer = Question?.Answers.FirstOrDefault(a => a.Chosen);
            if (answer == null) return;
            if (answer.Package == null) Choices.LeaveAlone(Question.App);
            else Choices.Confirm(Question.App, answer.Package);
            Save();
            ShowFound();
        }

        void SaveAndRefresh()
        {
            Save();
            Sort();
        }

        public void Save()
        {
            if (choicesPath == null) return;
            try { Choices.Save(choicesPath); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Problem = "Burnish couldn't save your choices: " + e.Message;
            }
        }

        // ---- Updating ----
        public Tab Tab { get; set; }
        public UpdateRun Run { get => run; set { run = value; Changed(); } }

        void StartUpdate(IEnumerable<AppItem> chosen) => Start(chosen.Select(a => new RunItem(a)).ToList());

        async void Start(IReadOnlyCollection<RunItem> items)
        {
            if (!CanInstall || items.Count == 0) return;
            if (Choices.RunInstallers == null && !AskHowToInstall()) return;
            var mine = Run = new UpdateRun(items);
            mine.PropertyChanged += (s, e) => Changed(nameof(PopupTitle));
            mine.Wondering += item => Told?.Invoke(item.Name + " needs an answer", item.ProblemText);
            await Updater.RunAsync(mine, Choices.RunInstallers == true, Choices.KeepOldVersions);
            // Whoever goes back from a version doesn't want it offered again the next minute. A newer one still shows.
            foreach (var item in mine.Items.Where(i => i.Back != null && i.IsDone)) Choices.Skip(item.App.Result, item.App.Version);
            if (mine.Items.Any(i => i.Back != null)) Save();
            mine.IsOver = true;
            Told?.Invoke(mine.Summary, mine.AllWell ? "Everything went well." : "Open Burnish to see what's left.");
            if (mine.AllWell) Run = null; // nothing left to read
            else Changed();
            await CheckAsync();
        }

        // ---- Diagnostics ----
        public string Diagnostics()
        {
            var text = new StringBuilder();
            text.AppendLine($"Burnish {SettingsModel.VersionNumber}, {Environment.OSVersion}, {(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")}");
            text.AppendLine($"Checked: {(checkedAt == null ? "never" : checkedAt.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC")}");
            if (problem.Length > 0) text.AppendLine(problem);
            text.AppendLine(UpToDateText + ", " + InstalledSummary).AppendLine();
            foreach (var a in all)
                text.AppendLine($"{a.Place}: {a.App.Name} | listed {a.App.ListedVersion} | file {a.App.FileVersion} | new {a.NewVersion} | {a.Result.Match.Confidence} {a.Result.Match.Package?.Id} | {a.Result.Match.Reason} | {a.Result.Reason}");
            return text.ToString();
        }
    }

    /// <summary>The Settings page. Every change is saved at once.</summary>
    sealed class SettingsModel : Observable
    {
        readonly Model model;
        Choices Choices => model.Choices;

        public SettingsModel(Model model) => this.model = model;

        void Keep(Action change)
        {
            change();
            model.Save();
            Changed();
        }

        static Option O(string text, object value) => new Option { Text = text, Value = value };
        public Option[] Times { get; } = { O("Once a day", 24), O("Every 6 hours", 6), O("Once a week", 168), O("Only when I ask", 0) };
        public Option[] Looks { get; } = { O("Same as Windows", Look.SameAsWindows), O("Pale", Look.Pale), O("Dark", Look.Dark) };
        public Option[] Waits { get; } = { O("1 day", 1), O("3 days", 3), O("1 week", 7), O("2 weeks", 14) };
        public Option[] Policies { get; } = { O("Ask me", Policy.Ask), O("Install it for me", Policy.Install), O("Never tell me", Policy.Never) };

        public int CheckEvery { get => Choices.CheckEveryHours; set => Keep(() => Choices.CheckEveryHours = value); }
        public bool Notify { get => Choices.Notify; set => Keep(() => Choices.Notify = value); }
        public Look Look { get => Choices.Look; set => Keep(() => { Choices.Look = value; Theme.Use(value); }); }
        public bool Glass { get => Choices.Glass && CanGlass; set => Keep(() => { Choices.Glass = value; Theme.UseGlass(value); }); }
        public bool CanGlass => Theme.CanGlass;
        public bool KeepBurnishUpdated { get => Choices.KeepBurnishUpdated; set => Keep(() => Choices.KeepBurnishUpdated = value); }
        // Two answers to one question, neither chosen until the person has been asked.
        public bool RunThem => Choices.RunInstallers == true;
        public bool ShowThem => Choices.RunInstallers == false;
        public void ChooseInstaller(bool run)
        {
            if (Choices.RunInstallers != run) Keep(() => Choices.RunInstallers = run);
        }
        public bool WithoutAsking { get => Choices.UpdateWithoutAsking; set => Keep(() => Choices.UpdateWithoutAsking = value); }
        public int Wait { get => Choices.WaitDays; set => Keep(() => Choices.WaitDays = value); }
        public bool KeepOld { get => Choices.KeepOldVersions; set => Keep(() => { Choices.KeepOldVersions = value; if (!value) Task.Run(Past.Forget); }); }
        public bool Community { get => Choices.CommunityFixes; set => Keep(() => Choices.CommunityFixes = value); }
        public bool StartsWithWindows { get => Startup.IsOn; set { Startup.Set(value); Changed(); } }

        public static string VersionNumber => Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        public string VersionText => "Burnish " + VersionNumber;
    }
}
