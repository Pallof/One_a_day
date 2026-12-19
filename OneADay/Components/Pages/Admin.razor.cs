using Microsoft.AspNetCore.Components.Forms;
using OneADay.Models;
using OneADay.Services;

namespace OneADay.Components.Pages;

public partial class Admin
{
    private BrainTeaser _form = new();
    private Guid? _editingId;
    private string? _savedMessage;
    private string? _dateWarning;
    private string _tagsText = string.Empty;
    private string? _imageError;
    private string? _imageNote;           // a picture big enough to load slowly on a phone
    private string? _originalImageName;   // image the teaser had when Edit was opened

    private const int MaxImageAltLength = 400;

    /// <summary>Above this, a picture still saves, with a note: it loads slowly on a phone.</summary>
    private const long SuggestedMaxImageBytes = 200 * 1024;

    private bool PictureNeedsDescription =>
        !string.IsNullOrWhiteSpace(_form.ImageFileName) && string.IsNullOrWhiteSpace(_form.ImageAlt);

    /// <summary>Whether this question gets a closeness meter, and why, under the tick (PRD 02).</summary>
    private string MeterNote => _form.ClosenessAnswer() is not { } answer
        ? "This answer gets no meter either way: only a first answer that's one amount of 10 or more does, like 212, 35 mph or 50%."
        : _form.NoClosenessMeter
            ? "Off. A wrong number gets the usual \"Not quite\" and nothing more."
            : $"On. A wrong number gets Cold, Warm or Close, measured from {answer:0.###}. Tick this where a " +
              "classic wrong answer is close to the right one, so Close would be a hint, or where the number " +
              "isn't an amount, like the next term of a sequence.";

    private DateOnly _today;
    private IReadOnlyList<BrainTeaser> _all = [];
    private IReadOnlyList<TeaserSuggestion> _suggestions = [];
    private int _blockedCount;
    private IReadOnlyList<IssueReport> _issues = [];
    private int _issuesBlockedCount;
    private IReadOnlyList<DailyRun> _recentRuns = [];
    private IReadOnlyDictionary<Guid, int> _showCounts = new Dictionary<Guid, int>();

    private int _boxRemaining;
    private int _bankSize;

    /// <summary>Questions that have never run, by this Mac's copy of the history (PRD 08).</summary>
    private int _waiting;
    private IReadOnlySet<Guid> _shown = new HashSet<Guid>();
    private Guid? _runningToday;
    private IReadOnlyList<(DateOnly Day, BrainTeaser Teaser)> _upcoming = [];
    private QueueStatus _queue = new(0, null);

    /// <summary>Times shown, and the draw weight that follows from it.</summary>
    private string ShowSummary(Guid teaserId)
    {
        var shows = _showCounts.GetValueOrDefault(teaserId);
        return $"{shows}x (weight {TeaserRotation.WeightFor(shows):0.00})";
    }

    private void ResetBox()
    {
        Rotation.ResetBox();
        Refresh();
    }

    private List<string> ParsedTags => _tagsText
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    protected override void OnInitialized()
    {
        _today = AppTime.Today;
        ResetForm();
        Refresh();
    }

    private void Refresh()
    {
        _all = Store.GetAll();
        _suggestions = Suggestions.GetAll();
        _blockedCount = Suggestions.BlockedCount;
        _issues = Issues.GetAll();
        _issuesBlockedCount = Issues.BlockedCount;

        var snapshot = Rotation.Snapshot();
        _boxRemaining = snapshot.Remaining;
        _recentRuns = snapshot.Recent;
        _showCounts = snapshot.ShowCounts;
        _bankSize = Schedule.BankOn(_today).Count;
        _shown = Rotation.ShownIds();
        _waiting = _all.Count(t => !_shown.Contains(t.Id));
        _runningToday = Rotation.RunFor(_today)?.TeaserId;
        // Start from _today so an unsettled today claims its own teaser before tomorrow is counted.
        var upcomingFromToday = Schedule.Upcoming(_today);
        _upcoming = upcomingFromToday.Where(entry => entry.Day > _today).ToList();
        _queue = QueueStatus.From(upcomingFromToday, _today);

        RefreshJevReviews();
    }

    private void ResetForm(bool discardStaged = true)
    {
        if (discardStaged)
        {
            DiscardStagedImage();
        }
        _editingId = null;
        _originalImageName = null;
        _tagsText = string.Empty;
        _imageError = null;
        _imageNote = null;
        _form = new BrainTeaser { Date = BackOfTheQueue() };
        _dateWarning = null;
    }

    /// <summary>
    /// The default date: after the last question still waiting, both its date and the day it
    /// runs, and no earlier than tomorrow, skipping a date already taken. So a new question goes
    /// to the back of the queue, and its date is usually the day it runs (PRD 05).
    /// </summary>
    private DateOnly BackOfTheQueue()
    {
        var shown = Rotation.ShownIds();
        var lastDate = Store.GetAll()
            .Where(t => !t.Pinned && !shown.Contains(t.Id))
            .Select(t => t.Date)
            .DefaultIfEmpty(_today)
            .Max();
        // A gap or a date already gone moves the day a question runs away from its date. A pin on
        // its own day is skipped below as a taken date.
        var lastDay = Schedule.Upcoming(_today.AddDays(1))
            .Where(u => !(u.Teaser.Pinned && u.Day == u.Teaser.Date))
            .Select(u => u.Day)
            .DefaultIfEmpty(_today)
            .Max();
        var date = new[] { lastDate, lastDay, _today }.Max().AddDays(1);
        while (Store.GetForDate(date) is not null)
        {
            date = date.AddDays(1);
        }
        return date;
    }

    private void Edit(BrainTeaser teaser)
    {
        DiscardStagedImage();   // drop an un-saved upload from any in-progress form
        _editingId = teaser.Id;
        _originalImageName = teaser.ImageFileName;
        _tagsText = string.Join(", ", teaser.Tags);
        _form = new BrainTeaser
        {
            Id = teaser.Id,
            Date = teaser.Date,
            Pinned = teaser.Pinned,
            Difficulty = teaser.Difficulty,
            Tags = new List<string>(teaser.Tags),
            ImageFileName = teaser.ImageFileName,
            ImageAlt = teaser.ImageAlt,
            Question = teaser.Question,
            Answer = teaser.Answer,
            NotAccepted = teaser.NotAccepted,
            Hint = teaser.Hint,
            Solution = teaser.Solution,
            SuggestedBy = teaser.SuggestedBy,
            NoClosenessMeter = teaser.NoClosenessMeter,
        };
        _savedMessage = null;
        _dateWarning = null;
        _imageError = null;
        _imageNote = null;
    }

    private Task SaveAsync()
    {
        var existing = Store.GetForDate(_form.Date);
        if (existing is not null && existing.Id != _form.Id)
        {
            _dateWarning = $"There is already a teaser on {_form.Date:d MMM yyyy}. Pick another date or edit that one below.";
            return Task.CompletedTask;
        }

        // The button is disabled without one, but only in the browser.
        if (PictureNeedsDescription)
        {
            return Task.CompletedTask;
        }

        _form.Tags = ParsedTags;
        _form.NotAccepted = string.IsNullOrWhiteSpace(_form.NotAccepted) ? null : _form.NotAccepted.Trim();
        _form.SuggestedBy = CreditName.Clean(_form.SuggestedBy);
        _form.ImageAlt = string.IsNullOrWhiteSpace(_form.ImageFileName)
            ? null
            : TextLimit.Clip(_form.ImageAlt, MaxImageAltLength);
        Store.Save(_form);

        // Original image was replaced or removed during this edit -> clean it up.
        if (_originalImageName is not null && _originalImageName != _form.ImageFileName)
        {
            Images.Delete(_originalImageName);
        }

        _savedMessage = SavedMessage(_form);
        ResetForm(discardStaged: false);   // the image just saved is now committed
        Refresh();
        return Task.CompletedTask;
    }

    /// <summary>
    /// When the question just saved is due, from this Mac's copy of the history. A question that
    /// has run before, and isn't pinned ahead, comes back through the box, so it has no day.
    /// </summary>
    private string SavedMessage(BrainTeaser saved)
    {
        var question = Truncate(saved.Question, 50);
        var due = Schedule.Upcoming(_today.AddDays(1)).FirstOrDefault(u => u.Teaser.Id == saved.Id);
        if (due.Teaser is null)
        {
            return $"Saved! \"{question}\".";
        }
        return saved.Pinned && due.Day == saved.Date
            ? $"Saved! \"{question}\" is pinned to {due.Day:dddd d MMMM yyyy}."
            : $"Saved! \"{question}\" is due on {due.Day:dddd d MMMM yyyy}.";
    }

    private async Task OnImageSelected(InputFileChangeEventArgs e)
    {
        var file = e.File;
        if (!ImageStore.IsAllowedType(file.ContentType))
        {
            _imageError = "Please choose a PNG, JPG, GIF, or WebP image.";
            return;
        }
        if (file.Size > ImageStore.MaxBytes)
        {
            _imageError = "Image must be under 3 MB.";
            return;
        }
        _imageError = null;
        DiscardStagedImage();   // replacing a previous un-saved upload
        _form.ImageFileName = await Images.SaveAsync(file);
        _imageNote = file.Size > SuggestedMaxImageBytes
            ? $"This picture is {file.Size / 1024:N0} KB, so it will load slowly on a phone. Aim for under {SuggestedMaxImageBytes / 1024} KB."
            : null;
    }

    private void RemoveImage()
    {
        DiscardStagedImage();
        _form.ImageFileName = null;
        _form.ImageAlt = null;
        _imageError = null;
        _imageNote = null;
    }

    /// <summary>Deletes a just-uploaded image that hasn't been committed to a saved teaser.</summary>
    private void DiscardStagedImage()
    {
        if (_form.ImageFileName is not null && _form.ImageFileName != _originalImageName)
        {
            Images.Delete(_form.ImageFileName);
        }
    }

    private string StatsSummary(Guid teaserId)
    {
        var stats = Stats.Get(teaserId);
        return stats.TotalSubmissions == 0
            ? "no answers yet"
            : $"{stats.SuccessfulSubmissions:N0}/{stats.TotalSubmissions:N0} successful";
    }

    private void Delete(Guid id)
    {
        var teaser = _all.FirstOrDefault(t => t.Id == id);
        Images.Delete(teaser?.ImageFileName);
        Store.Delete(id);
        Stats.Remove(id);
        if (_editingId == id)
        {
            ResetForm();
        }
        Refresh();
    }

    private void UseSuggestion(TeaserSuggestion suggestion)
    {
        // Pre-fill the add form; the suggested solution lands in Solution for
        // manual splitting into Answer/Solution before saving, and the name to credit
        // goes with it into the bank.
        DiscardStagedImage();
        _editingId = null;
        _originalImageName = null;
        _tagsText = string.Empty;
        _imageError = null;
        _form = new BrainTeaser
        {
            Date = BackOfTheQueue(),
            Difficulty = Enum.TryParse<Difficulty>(suggestion.Difficulty, out var d) ? d : Difficulty.Medium,
            Question = suggestion.Question,
            Solution = suggestion.SolutionAndHint,
            SuggestedBy = string.IsNullOrEmpty(suggestion.AuthorName) ? null : suggestion.AuthorName,
        };
        _savedMessage = null;
        _dateWarning = null;
    }

    private void DeleteSuggestion(Guid id)
    {
        Suggestions.Delete(id);
        Refresh();
    }

    private void SetIssueStatus(Guid id, string? statusName)
    {
        if (Enum.TryParse<IssueStatus>(statusName, out var status))
        {
            Issues.SetStatus(id, status);
            Refresh();
        }
    }

    private void DeleteIssue(Guid id)
    {
        Issues.Delete(id);
        Refresh();
    }

    /// <summary>Jump straight from a report to editing the teaser it's about.</summary>
    private void EditById(Guid teaserId)
    {
        var teaser = _all.FirstOrDefault(t => t.Id == teaserId);
        if (teaser is not null)
        {
            Edit(teaser);
        }
    }

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";
}
