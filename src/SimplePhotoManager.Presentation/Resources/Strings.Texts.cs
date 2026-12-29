using System.Globalization;
using System.Resources;

namespace SimplePhotoManager.Presentation;

/// <summary>
/// Gives the texts shown to the user, read from <c>Strings.resx</c> for the current UI culture.
/// </summary>
/// <remarks>
/// The neutral resources are Vietnamese. A culture without its own <c>Strings.&lt;code&gt;.resx</c> falls back to
/// them, so adding a language only needs a new file.
/// </remarks>
public static partial class Strings
{
    private const string _Auto = "auto";

    private static readonly ResourceManager _manager =
        new("SimplePhotoManager.Presentation.Resources.Strings", typeof(Strings).Assembly);

    /// <summary>Gets the title of the main window.</summary>
    public static string Shell_WindowTitle => _Get(nameof(Shell_WindowTitle));

    /// <summary>Gets the text of the tab that opens the import screen.</summary>
    public static string Shell_TabImport => _Get(nameof(Shell_TabImport));

    /// <summary>Gets the tooltip of the tab that opens the import screen.</summary>
    public static string Shell_TabImportTip => _Get(nameof(Shell_TabImportTip));

    /// <summary>Gets the text of the tab that opens the viewing screen.</summary>
    public static string Shell_TabViewing => _Get(nameof(Shell_TabViewing));

    /// <summary>Gets the tooltip of the tab that opens the viewing screen.</summary>
    public static string Shell_TabViewingTip => _Get(nameof(Shell_TabViewingTip));

    /// <summary>Gets the text of the button of the memory card notice that imports from the card.</summary>
    public static string Shell_CardImport => _Get(nameof(Shell_CardImport));

    /// <summary>Gets the tooltip of the import button of the memory card notice when it can be used.</summary>
    public static string Shell_ImportCardHint => _Get(nameof(Shell_ImportCardHint));

    /// <summary>Gets the tooltip of the import button of the memory card notice while an import is running.</summary>
    public static string Shell_ImportCardBusy => _Get(nameof(Shell_ImportCardBusy));

    /// <summary>Gets the label of the button that ejects the memory card of the notice.</summary>
    public static string Shell_EjectCard => _Get(nameof(Shell_EjectCard));

    /// <summary>Gets the tooltip of the eject button of the memory card notice.</summary>
    public static string Shell_EjectCardHint => _Get(nameof(Shell_EjectCardHint));

    /// <summary>Gets the notice shown when the card could not be ejected; <c>{0}</c> is the card name.</summary>
    public static string Shell_EjectFailed => _Get(nameof(Shell_EjectFailed));

    /// <summary>Gets the notice for one inserted card; <c>{0}</c> is the card name.</summary>
    public static string Shell_CardNoticeOne => _Get(nameof(Shell_CardNoticeOne));

    /// <summary>Gets the notice for several inserted cards; <c>{0}</c> is their number, <c>{1}</c> their names.</summary>
    public static string Shell_CardNoticeMany => _Get(nameof(Shell_CardNoticeMany));

    /// <summary>Gets the sentence shown in place of the editing screen, which does not exist yet.</summary>
    public static string Shell_EditingPlaceholder => _Get(nameof(Shell_EditingPlaceholder));

    /// <summary>Gets the sentence shown in place of the settings screen, which does not exist yet.</summary>
    public static string Shell_SettingsPlaceholder => _Get(nameof(Shell_SettingsPlaceholder));

    /// <summary>Gets the text of the button that cancels a question shown inside the window.</summary>
    public static string Dialog_Cancel => _Get(nameof(Dialog_Cancel));

    /// <summary>Gets the heading of the source of the import screen.</summary>
    public static string Import_SourceLabel => _Get(nameof(Import_SourceLabel));

    /// <summary>Gets the text of the button that chooses a folder as the source.</summary>
    public static string Import_PickFolder => _Get(nameof(Import_PickFolder));

    /// <summary>Gets the heading of the target folder of the import screen.</summary>
    public static string Import_TargetLabel => _Get(nameof(Import_TargetLabel));

    /// <summary>Gets the text of the button that changes the target folder.</summary>
    public static string Import_ChangeTarget => _Get(nameof(Import_ChangeTarget));

    /// <summary>Gets the heading of the folder template list.</summary>
    public static string Import_TemplateLabel => _Get(nameof(Import_TemplateLabel));

    /// <summary>Gets the text of the button that opens the template editor.</summary>
    public static string Import_EditTemplate => _Get(nameof(Import_EditTemplate));

    /// <summary>Gets the heading of the event name box.</summary>
    public static string Import_EventLabel => _Get(nameof(Import_EventLabel));

    /// <summary>Gets the heading of the preview of the target folders.</summary>
    public static string Import_PathPreviewLabel => _Get(nameof(Import_PathPreviewLabel));

    /// <summary>Gets the text of the button that ticks every new file.</summary>
    public static string Import_SelectAllNew => _Get(nameof(Import_SelectAllNew));

    /// <summary>Gets the text of the button that unticks every file.</summary>
    public static string Import_SelectNone => _Get(nameof(Import_SelectNone));

    /// <summary>Gets the text of the button that stops a running import.</summary>
    public static string Import_Cancel => _Get(nameof(Import_Cancel));

    /// <summary>Gets the line under the progress that tells what happens when the import is stopped.</summary>
    public static string Import_CancelNote => _Get(nameof(Import_CancelNote));

    /// <summary>Gets the caption under the number of imported files in the result.</summary>
    public static string Import_CountImported => _Get(nameof(Import_CountImported));

    /// <summary>Gets the caption under the number of files already at the target in the result.</summary>
    public static string Import_CountAlreadyThere => _Get(nameof(Import_CountAlreadyThere));

    /// <summary>Gets the caption under the number of failed files in the result.</summary>
    public static string Import_CountFailed => _Get(nameof(Import_CountFailed));

    /// <summary>Gets the caption under the number of unsupported files in the result.</summary>
    public static string Import_CountUnsupported => _Get(nameof(Import_CountUnsupported));

    /// <summary>Gets the line that explains how files are counted in the result.</summary>
    public static string Import_CountNote => _Get(nameof(Import_CountNote));

    /// <summary>Gets the text of the button that opens the folder just imported.</summary>
    public static string Import_OpenImportedFolder => _Get(nameof(Import_OpenImportedFolder));

    /// <summary>Gets the text of the button that closes the result and shows the files again.</summary>
    public static string Import_BackToList => _Get(nameof(Import_BackToList));

    /// <summary>Gets the tooltip of the check box of a shooting day.</summary>
    public static string Import_DayCheckTip => _Get(nameof(Import_DayCheckTip));

    /// <summary>Gets the tooltip of the check box of one file.</summary>
    public static string Import_CellCheckTip => _Get(nameof(Import_CellCheckTip));

    /// <summary>Gets the tag shown on a file that was imported before.</summary>
    public static string Import_AlreadyImportedTag => _Get(nameof(Import_AlreadyImportedTag));

    /// <summary>Gets the reason the import button is disabled when there is no source.</summary>
    public static string Import_NoSourceReason => _Get(nameof(Import_NoSourceReason));

    /// <summary>Gets the reason the import button is disabled while the source is being listed.</summary>
    public static string Import_ScanningReason => _Get(nameof(Import_ScanningReason));

    /// <summary>Gets the reason a control is disabled while files are being copied.</summary>
    public static string Import_ImportingReason => _Get(nameof(Import_ImportingReason));

    /// <summary>Gets the reason the import button is disabled when no target is chosen; also the target label then.</summary>
    public static string Import_NoTargetReason => _Get(nameof(Import_NoTargetReason));

    /// <summary>Gets the reason the import button is disabled when the target is on the memory card.</summary>
    public static string Import_TargetOnCardReason => _Get(nameof(Import_TargetOnCardReason));

    /// <summary>Gets the reason the import button is disabled when no file is ticked.</summary>
    public static string Import_NothingSelectedReason => _Get(nameof(Import_NothingSelectedReason));

    /// <summary>Gets the reason the selection buttons are disabled when there are no files.</summary>
    public static string Import_NoFilesReason => _Get(nameof(Import_NoFilesReason));

    /// <summary>Gets the reason the cancel button is disabled after stopping was asked.</summary>
    public static string Import_CancellingReason => _Get(nameof(Import_CancellingReason));

    /// <summary>Gets the line shown when every photo is safely at the target.</summary>
    public static string Import_Verified => _Get(nameof(Import_Verified));

    /// <summary>Gets the source label before any source is chosen.</summary>
    public static string Import_NoSourceLabel => _Get(nameof(Import_NoSourceLabel));

    /// <summary>Gets the message shown when the memory card chosen as the source was taken out.</summary>
    public static string Import_CardRemoved => _Get(nameof(Import_CardRemoved));

    /// <summary>Gets the text of the main import button; <c>{0}</c> is the number of ticked files.</summary>
    public static string Import_ButtonText => _Get(nameof(Import_ButtonText));

    /// <summary>Gets the tooltip of the main import button when it can be used.</summary>
    public static string Import_ImportHint => _Get(nameof(Import_ImportHint));

    /// <summary>Gets the tooltip of the button that chooses a folder as the source.</summary>
    public static string Import_PickSourceHint => _Get(nameof(Import_PickSourceHint));

    /// <summary>Gets the tooltip of the button that changes the target folder.</summary>
    public static string Import_PickTargetHint => _Get(nameof(Import_PickTargetHint));

    /// <summary>Gets the tooltip of the folder template list.</summary>
    public static string Import_TemplateHint => _Get(nameof(Import_TemplateHint));

    /// <summary>Gets the tooltip of the button that opens the template editor.</summary>
    public static string Import_EditTemplateHint => _Get(nameof(Import_EditTemplateHint));

    /// <summary>Gets the tooltip of the button that ticks every new file.</summary>
    public static string Import_SelectAllNewHint => _Get(nameof(Import_SelectAllNewHint));

    /// <summary>Gets the tooltip of the button that unticks every file.</summary>
    public static string Import_SelectNoneHint => _Get(nameof(Import_SelectNoneHint));

    /// <summary>Gets the tooltip of the button of an inserted memory card.</summary>
    public static string Import_UseCardHint => _Get(nameof(Import_UseCardHint));

    /// <summary>Gets the tooltip of the button that stops a running import.</summary>
    public static string Import_CancelHint => _Get(nameof(Import_CancelHint));

    /// <summary>Gets the name of a memory card source; <c>{0}</c> is the card label and drive.</summary>
    public static string Import_CardLabel => _Get(nameof(Import_CardLabel));

    /// <summary>Gets the line above the grid; <c>{0}</c> is the number of files, <c>{1}</c> the ticked ones.</summary>
    public static string Import_SelectionSummary => _Get(nameof(Import_SelectionSummary));

    /// <summary>Gets the number of files next to a shooting day; <c>{0}</c> is that number.</summary>
    public static string Import_DayCount => _Get(nameof(Import_DayCount));

    /// <summary>Gets the message shown instead of the grid when there is no source.</summary>
    public static string Import_EmptyNoSource => _Get(nameof(Import_EmptyNoSource));

    /// <summary>Gets the message shown instead of the grid while the source is being listed.</summary>
    public static string Import_EmptyScanning => _Get(nameof(Import_EmptyScanning));

    /// <summary>Gets the message shown instead of the grid when the source has no file to import.</summary>
    public static string Import_EmptyNoFiles => _Get(nameof(Import_EmptyNoFiles));

    /// <summary>Gets the hint of the disabled event box; <c>{0}</c> is the event field code of the template.</summary>
    public static string Import_EventMissing => _Get(nameof(Import_EventMissing));

    /// <summary>Gets the placeholder of the event box on the import screen.</summary>
    public static string Import_EventExample => _Get(nameof(Import_EventExample));

    /// <summary>Gets the line about unsupported files; <c>{0}</c> is their number, <c>{1}</c> their names.</summary>
    public static string Import_UnsupportedSummary => _Get(nameof(Import_UnsupportedSummary));

    /// <summary>Gets the message shown in a cell whose file cannot be read.</summary>
    public static string Import_ThumbnailCorrupt => _Get(nameof(Import_ThumbnailCorrupt));

    /// <summary>Gets the message shown in a cell whose kind cannot be shown yet; <c>{0}</c> is the kind.</summary>
    public static string Import_ThumbnailNotViewable => _Get(nameof(Import_ThumbnailNotViewable));

    /// <summary>Gets the name of the video kind of file.</summary>
    public static string Import_KindVideo => _Get(nameof(Import_KindVideo));

    /// <summary>Gets the name of the kind of image files that are neither JPEG, HEIC nor RAW.</summary>
    public static string Import_KindOtherImage => _Get(nameof(Import_KindOtherImage));

    /// <summary>Gets the name of the kind of files the app does not handle.</summary>
    public static string Import_KindUnsupported => _Get(nameof(Import_KindUnsupported));

    /// <summary>Gets the title of the progress panel; <c>{0}</c> is the number of files being copied.</summary>
    public static string Import_ProgressTitle => _Get(nameof(Import_ProgressTitle));

    /// <summary>Gets the title of the progress panel after stopping was asked.</summary>
    public static string Import_ProgressCancelling => _Get(nameof(Import_ProgressCancelling));

    /// <summary>Gets the line under the progress bar; <c>{0}</c> is the finished files, <c>{1}</c> the total.</summary>
    public static string Import_ProgressText => _Get(nameof(Import_ProgressText));

    /// <summary>Gets the message shown when the import was cancelled without a result.</summary>
    public static string Import_Cancelled => _Get(nameof(Import_Cancelled));

    /// <summary>Gets the message shown when the import failed; <c>{0}</c> is the error.</summary>
    public static string Import_Failed => _Get(nameof(Import_Failed));

    /// <summary>Gets the message shown when the source cannot be listed; <c>{0}</c> is the error.</summary>
    public static string Import_ReadSourceFailed => _Get(nameof(Import_ReadSourceFailed));

    /// <summary>Gets the message shown when the settings cannot be saved; <c>{0}</c> is the error.</summary>
    public static string Import_SaveSettingsFailed => _Get(nameof(Import_SaveSettingsFailed));

    /// <summary>Gets the result title when the target has too little space; <c>{0}</c> is the missing gigabytes.</summary>
    public static string Import_NotEnoughSpace => _Get(nameof(Import_NotEnoughSpace));

    /// <summary>Gets the line under the result title when the target has too little space.</summary>
    public static string Import_NotEnoughSpaceNote => _Get(nameof(Import_NotEnoughSpaceNote));

    /// <summary>Gets the result title when the user stopped the import.</summary>
    public static string Import_ResultStopped => _Get(nameof(Import_ResultStopped));

    /// <summary>Gets the result title when some files could not be copied.</summary>
    public static string Import_ResultWithErrors => _Get(nameof(Import_ResultWithErrors));

    /// <summary>Gets the result title when the import ended without errors.</summary>
    public static string Import_ResultDone => _Get(nameof(Import_ResultDone));

    /// <summary>Gets the warning above the list of files that are not safely at the target.</summary>
    public static string Import_IssuesTitle => _Get(nameof(Import_IssuesTitle));

    /// <summary>Gets the line of a failed file; <c>{0}</c> is its name, <c>{1}</c> the error in brackets or empty.</summary>
    public static string Import_IssueFailed => _Get(nameof(Import_IssueFailed));

    /// <summary>Gets the line of an unsupported file; <c>{0}</c> is its name.</summary>
    public static string Import_IssueUnsupported => _Get(nameof(Import_IssueUnsupported));

    /// <summary>Gets the line of the unticked files; <c>{0}</c> is their number, <c>{1}</c> the first names.</summary>
    public static string Import_IssueNotSelected => _Get(nameof(Import_IssueNotSelected));

    /// <summary>Gets the line of the files left by cancelling; <c>{0}</c> is their number, <c>{1}</c> the first names.</summary>
    public static string Import_IssueCancelled => _Get(nameof(Import_IssueCancelled));

    /// <summary>Gets the title of the template editor.</summary>
    public static string Template_Title => _Get(nameof(Template_Title));

    /// <summary>Gets the text of the button that closes the template editor without saving.</summary>
    public static string Template_Cancel => _Get(nameof(Template_Cancel));

    /// <summary>Gets the tooltip of the button that closes the template editor without saving.</summary>
    public static string Template_CancelTip => _Get(nameof(Template_CancelTip));

    /// <summary>Gets the text of the button that saves the edited template as a new one.</summary>
    public static string Template_SaveAsNew => _Get(nameof(Template_SaveAsNew));

    /// <summary>Gets the text of the button that replaces the template in use.</summary>
    public static string Template_Save => _Get(nameof(Template_Save));

    /// <summary>Gets the text of the button that removes a level.</summary>
    public static string Template_RemoveLevel => _Get(nameof(Template_RemoveLevel));

    /// <summary>Gets the tooltip of the button that moves a field one place left.</summary>
    public static string Template_MoveLeftTip => _Get(nameof(Template_MoveLeftTip));

    /// <summary>Gets the tooltip of the button that moves a field one place right.</summary>
    public static string Template_MoveRightTip => _Get(nameof(Template_MoveRightTip));

    /// <summary>Gets the tooltip of the button that removes a field.</summary>
    public static string Template_RemoveTokenTip => _Get(nameof(Template_RemoveTokenTip));

    /// <summary>Gets the text of the button that opens the panel adding fields to a level.</summary>
    public static string Template_AddToken => _Get(nameof(Template_AddToken));

    /// <summary>Gets the tooltip of the button that opens the panel adding fields to a level.</summary>
    public static string Template_AddTokenTip => _Get(nameof(Template_AddTokenTip));

    /// <summary>Gets the placeholder of the box where the user types a piece of text.</summary>
    public static string Template_FreeTextPlaceholder => _Get(nameof(Template_FreeTextPlaceholder));

    /// <summary>Gets the text of the button that adds the typed text to a level.</summary>
    public static string Template_AddText => _Get(nameof(Template_AddText));

    /// <summary>Gets the text of the button that adds a level.</summary>
    public static string Template_AddLevel => _Get(nameof(Template_AddLevel));

    /// <summary>Gets the heading of the event box of the template editor.</summary>
    public static string Template_EventLabel => _Get(nameof(Template_EventLabel));

    /// <summary>Gets the placeholder of the event box of the template editor.</summary>
    public static string Template_EventExample => _Get(nameof(Template_EventExample));

    /// <summary>Gets the reason no level can be added; <c>{0}</c> is the maximum number of levels.</summary>
    public static string Template_MaxLevelsReason => _Get(nameof(Template_MaxLevelsReason));

    /// <summary>Gets the reason no template can be added; <c>{0}</c> is the maximum number of templates.</summary>
    public static string Template_MaxSavedReason => _Get(nameof(Template_MaxSavedReason));

    /// <summary>Gets the reason an empty template cannot be saved.</summary>
    public static string Template_EmptyReason => _Get(nameof(Template_EmptyReason));

    /// <summary>Gets the reason the only level cannot be removed.</summary>
    public static string Template_LastLevelReason => _Get(nameof(Template_LastLevelReason));

    /// <summary>Gets the label of a piece of text offered in the panel; <c>{0}</c> is that text.</summary>
    public static string Template_TextChoice => _Get(nameof(Template_TextChoice));

    /// <summary>Gets the label of a space, in the panel and on its chip.</summary>
    public static string Template_Space => _Get(nameof(Template_Space));

    /// <summary>Gets the heading of a level; <c>{0}</c> is its position, starting at 1.</summary>
    public static string Template_LevelTitle => _Get(nameof(Template_LevelTitle));

    /// <summary>Gets the tooltip of the button that removes a level when it can be used.</summary>
    public static string Template_RemoveLevelHint => _Get(nameof(Template_RemoveLevelHint));

    /// <summary>Gets the tooltip of the button that adds a level when it can be used.</summary>
    public static string Template_AddLevelHint => _Get(nameof(Template_AddLevelHint));

    /// <summary>Gets the tooltip of the button that replaces the template in use when it can be used.</summary>
    public static string Template_SaveHint => _Get(nameof(Template_SaveHint));

    /// <summary>Gets the tooltip of the button that saves a new template when it can be used.</summary>
    public static string Template_SaveAsNewHint => _Get(nameof(Template_SaveAsNewHint));

    /// <summary>Gets the heading above the example paths; <c>{0}</c> is their number.</summary>
    public static string Template_ExamplesTitle => _Get(nameof(Template_ExamplesTitle));

    /// <summary>Gets the heading above the example paths with the event; <c>{0}</c> is their number, <c>{1}</c> the event.</summary>
    public static string Template_ExamplesTitleWithEvent => _Get(nameof(Template_ExamplesTitleWithEvent));

    /// <summary>Gets the heading shown when the source has no file to use as an example.</summary>
    public static string Template_NoExamples => _Get(nameof(Template_NoExamples));

    /// <summary>Gets the heading shown without examples but with the event; <c>{0}</c> is the event.</summary>
    public static string Template_NoExamplesWithEvent => _Get(nameof(Template_NoExamplesWithEvent));

    /// <summary>Gets the words shown in place of an event name that was left empty.</summary>
    public static string Template_EventEmpty => _Get(nameof(Template_EventEmpty));

    /// <summary>Gets the message shown when the template cannot be saved; <c>{0}</c> is the error.</summary>
    public static string Template_SaveFailed => _Get(nameof(Template_SaveFailed));

    /// <summary>Gets the reason the typed text cannot be added while the box is empty.</summary>
    public static string Template_TypeTextFirst => _Get(nameof(Template_TypeTextFirst));

    /// <summary>Gets the reason the typed text is too long; <c>{0}</c> is the maximum number of characters.</summary>
    public static string Template_TextTooLong => _Get(nameof(Template_TextTooLong));

    /// <summary>Gets the reason the typed text has a character that is not allowed.</summary>
    public static string Template_TextForbidden => _Get(nameof(Template_TextForbidden));

    /// <summary>Gets the tooltip of the button that adds the typed text when it can be used.</summary>
    public static string Template_AddTextHint => _Get(nameof(Template_AddTextHint));

    /// <summary>Gets the text of the button that hides or shows the folder tree.</summary>
    public static string Viewing_TreeToggle => _Get(nameof(Viewing_TreeToggle));

    /// <summary>Gets the tooltip of the button that hides or shows the folder tree.</summary>
    public static string Viewing_TreeToggleTip => _Get(nameof(Viewing_TreeToggleTip));

    /// <summary>Gets the tooltip of the list that chooses the order of the grid.</summary>
    public static string Viewing_SortTip => _Get(nameof(Viewing_SortTip));

    /// <summary>Gets the name of the order by capture time.</summary>
    public static string Viewing_SortTakenAt => _Get(nameof(Viewing_SortTakenAt));

    /// <summary>Gets the name of the order by file name.</summary>
    public static string Viewing_SortName => _Get(nameof(Viewing_SortName));

    /// <summary>Gets the tooltip of the order direction button while the grid is in ascending order.</summary>
    public static string Viewing_SortAscendingTip => _Get(nameof(Viewing_SortAscendingTip));

    /// <summary>Gets the tooltip of the order direction button while the grid is in descending order.</summary>
    public static string Viewing_SortDescendingTip => _Get(nameof(Viewing_SortDescendingTip));

    /// <summary>Gets the tooltip of the button that opens the folder being viewed in File Explorer.</summary>
    public static string Viewing_OpenInExplorer => _Get(nameof(Viewing_OpenInExplorer));

    /// <summary>Gets the message shown when File Explorer could not be opened.</summary>
    public static string Viewing_OpenInExplorerFailed => _Get(nameof(Viewing_OpenInExplorerFailed));

    /// <summary>Gets the tooltip of the list that chooses the size of the cells.</summary>
    public static string Viewing_SizeTip => _Get(nameof(Viewing_SizeTip));

    /// <summary>Gets the name of the small cell size.</summary>
    public static string Viewing_SizeSmall => _Get(nameof(Viewing_SizeSmall));

    /// <summary>Gets the name of the medium cell size.</summary>
    public static string Viewing_SizeMedium => _Get(nameof(Viewing_SizeMedium));

    /// <summary>Gets the name of the large cell size.</summary>
    public static string Viewing_SizeLarge => _Get(nameof(Viewing_SizeLarge));

    /// <summary>Gets the text of the button that goes back from one photo to the grid.</summary>
    public static string Viewing_BackToGrid => _Get(nameof(Viewing_BackToGrid));

    /// <summary>Gets the tooltip of the button that goes back from one photo to the grid.</summary>
    public static string Viewing_BackToGridTip => _Get(nameof(Viewing_BackToGridTip));

    /// <summary>Gets the text of the button that switches between fit to screen and 100%.</summary>
    public static string Viewing_Fit => _Get(nameof(Viewing_Fit));

    /// <summary>Gets the text of the button that enters full screen.</summary>
    public static string Viewing_FullScreen => _Get(nameof(Viewing_FullScreen));

    /// <summary>Gets the tooltip of the button that enters full screen.</summary>
    public static string Viewing_FullScreenTip => _Get(nameof(Viewing_FullScreenTip));

    /// <summary>Gets the text of the button that opens the photo in the editing screen.</summary>
    public static string Viewing_Edit => _Get(nameof(Viewing_Edit));

    /// <summary>Gets the tooltip of the button that opens the photo in the editing screen.</summary>
    public static string Viewing_EditTip => _Get(nameof(Viewing_EditTip));

    /// <summary>Gets the text of the button that leaves full screen.</summary>
    public static string Viewing_ExitFullScreen => _Get(nameof(Viewing_ExitFullScreen));

    /// <summary>Gets the tooltip of the button that leaves full screen.</summary>
    public static string Viewing_ExitFullScreenTip => _Get(nameof(Viewing_ExitFullScreenTip));

    /// <summary>Gets the zoom level shown between the zoom buttons; <c>{0}</c> is the rounded percent.</summary>
    public static string Viewing_ZoomPercent => _Get(nameof(Viewing_ZoomPercent));

    /// <summary>Gets the tooltip of the zoom in button when it can be used.</summary>
    public static string Viewing_ZoomInHint => _Get(nameof(Viewing_ZoomInHint));

    /// <summary>Gets the tooltip of the zoom out button when it can be used.</summary>
    public static string Viewing_ZoomOutHint => _Get(nameof(Viewing_ZoomOutHint));

    /// <summary>Gets the tooltip of the fit or 100% button when it can be used.</summary>
    public static string Viewing_FitHint => _Get(nameof(Viewing_FitHint));

    /// <summary>Gets the reason the zoom buttons are disabled when the photo cannot be shown.</summary>
    public static string Viewing_NoZoomHint => _Get(nameof(Viewing_NoZoomHint));

    /// <summary>Gets the tooltip of the previous photo button when it can be used.</summary>
    public static string Viewing_PreviousHint => _Get(nameof(Viewing_PreviousHint));

    /// <summary>Gets the reason the previous photo button is disabled on the first photo.</summary>
    public static string Viewing_FirstPhotoReason => _Get(nameof(Viewing_FirstPhotoReason));

    /// <summary>Gets the tooltip of the next photo button when it can be used.</summary>
    public static string Viewing_NextHint => _Get(nameof(Viewing_NextHint));

    /// <summary>Gets the reason the next photo button is disabled on the last photo.</summary>
    public static string Viewing_LastPhotoReason => _Get(nameof(Viewing_LastPhotoReason));

    /// <summary>Gets the folder title before any folder is opened.</summary>
    public static string Viewing_NoFolder => _Get(nameof(Viewing_NoFolder));

    /// <summary>Gets the number of photos of the open folder; <c>{0}</c> is that number, already formatted.</summary>
    public static string Viewing_Summary => _Get(nameof(Viewing_Summary));

    /// <summary>Gets the message shown instead of the grid before any folder is opened.</summary>
    public static string Viewing_EmptyNoFolder => _Get(nameof(Viewing_EmptyNoFolder));

    /// <summary>Gets the message shown instead of the grid while the folder is being listed.</summary>
    public static string Viewing_EmptyLoading => _Get(nameof(Viewing_EmptyLoading));

    /// <summary>Gets the message shown instead of the grid when the folder cannot be read.</summary>
    public static string Viewing_EmptyError => _Get(nameof(Viewing_EmptyError));

    /// <summary>Gets the message shown instead of the grid when the folder has no photo that can be shown.</summary>
    public static string Viewing_EmptyNoPhotos => _Get(nameof(Viewing_EmptyNoPhotos));

    /// <summary>Gets the message shown for a RAW file without an embedded preview.</summary>
    public static string Viewing_NoEmbeddedPreview => _Get(nameof(Viewing_NoEmbeddedPreview));

    /// <summary>Gets the message shown for a RAW file that cannot be shown yet.</summary>
    public static string Viewing_RawNotSupported => _Get(nameof(Viewing_RawNotSupported));

    /// <summary>Gets the message shown for a HEIC file that cannot be shown yet.</summary>
    public static string Viewing_HeicNotSupported => _Get(nameof(Viewing_HeicNotSupported));

    /// <summary>Gets the message shown for any other kind of file that cannot be shown yet.</summary>
    public static string Viewing_KindNotSupported => _Get(nameof(Viewing_KindNotSupported));

    /// <summary>Gets the message shown in a cell whose file cannot be read.</summary>
    public static string Viewing_Corrupt => _Get(nameof(Viewing_Corrupt));

    /// <summary>Gets the message shown instead of a photo opened alone whose file cannot be read.</summary>
    public static string Viewing_SingleCorrupt => _Get(nameof(Viewing_SingleCorrupt));

    /// <summary>Gets the name of a drive in the folder tree; <c>{0}</c> is the drive, for example <c>C:</c>.</summary>
    public static string Viewing_DriveName => _Get(nameof(Viewing_DriveName));

    /// <summary>Gets the name of a drive in the folder tree when it has a name, for example "Windows (C:)".</summary>
    public static string Viewing_DriveLabeled => _Get(nameof(Viewing_DriveLabeled));

    /// <summary>Gets the placeholder shown under a folder while its subfolders are being read.</summary>
    public static string Viewing_FolderLoading => _Get(nameof(Viewing_FolderLoading));

    /// <summary>Gets the reason shown on the disabled buttons of a photo that is on a memory card.</summary>
    public static string Viewing_OnCardReason => _Get(nameof(Viewing_OnCardReason));

    /// <summary>Gets the text of the button that hides or shows the information panel.</summary>
    public static string Viewing_Info => _Get(nameof(Viewing_Info));

    /// <summary>Gets the tooltip of the button that hides or shows the information panel.</summary>
    public static string Viewing_InfoTip => _Get(nameof(Viewing_InfoTip));

    /// <summary>Gets the label of the file name in the information panel.</summary>
    public static string Viewing_InfoFileName => _Get(nameof(Viewing_InfoFileName));

    /// <summary>Gets the label of the folder in the information panel.</summary>
    public static string Viewing_InfoFolder => _Get(nameof(Viewing_InfoFolder));

    /// <summary>Gets the label of the file size in the information panel.</summary>
    public static string Viewing_InfoFileSize => _Get(nameof(Viewing_InfoFileSize));

    /// <summary>Gets the label of the size in pixels in the information panel.</summary>
    public static string Viewing_InfoDimensions => _Get(nameof(Viewing_InfoDimensions));

    /// <summary>Gets the label of the capture time in the information panel.</summary>
    public static string Viewing_InfoTakenAt => _Get(nameof(Viewing_InfoTakenAt));

    /// <summary>Gets the label of the camera in the information panel.</summary>
    public static string Viewing_InfoCamera => _Get(nameof(Viewing_InfoCamera));

    /// <summary>Gets the label of the lens in the information panel.</summary>
    public static string Viewing_InfoLens => _Get(nameof(Viewing_InfoLens));

    /// <summary>Gets the label of the focal length in the information panel.</summary>
    public static string Viewing_InfoFocalLength => _Get(nameof(Viewing_InfoFocalLength));

    /// <summary>Gets the label of the aperture in the information panel.</summary>
    public static string Viewing_InfoAperture => _Get(nameof(Viewing_InfoAperture));

    /// <summary>Gets the label of the exposure time in the information panel.</summary>
    public static string Viewing_InfoExposure => _Get(nameof(Viewing_InfoExposure));

    /// <summary>Gets the label of the ISO speed in the information panel.</summary>
    public static string Viewing_InfoIso => _Get(nameof(Viewing_InfoIso));

    /// <summary>Gets a file size in megabytes; <c>{0}</c> is the number.</summary>
    public static string Viewing_InfoMegabytes => _Get(nameof(Viewing_InfoMegabytes));

    /// <summary>Gets a file size in kilobytes; <c>{0}</c> is the number.</summary>
    public static string Viewing_InfoKilobytes => _Get(nameof(Viewing_InfoKilobytes));

    /// <summary>Gets a size in pixels; <c>{0}</c> is the width and <c>{1}</c> the height.</summary>
    public static string Viewing_InfoDimensionsValue => _Get(nameof(Viewing_InfoDimensionsValue));

    /// <summary>Gets a focal length; <c>{0}</c> is the number of millimetres.</summary>
    public static string Viewing_InfoFocalLengthValue => _Get(nameof(Viewing_InfoFocalLengthValue));

    /// <summary>Gets an aperture; <c>{0}</c> is the f-number.</summary>
    public static string Viewing_InfoApertureValue => _Get(nameof(Viewing_InfoApertureValue));

    /// <summary>Gets an exposure shorter than one second; <c>{0}</c> is the denominator of the fraction.</summary>
    public static string Viewing_InfoExposureFraction => _Get(nameof(Viewing_InfoExposureFraction));

    /// <summary>Gets an exposure of one second or more; <c>{0}</c> is the number of seconds.</summary>
    public static string Viewing_InfoExposureSeconds => _Get(nameof(Viewing_InfoExposureSeconds));

    /// <summary>Gets the text of the "Pick" button of a photo that is not picked.</summary>
    public static string Viewing_Pick => _Get(nameof(Viewing_Pick));

    /// <summary>Gets the text of the "Pick" button of a photo that is picked.</summary>
    public static string Viewing_Picked => _Get(nameof(Viewing_Picked));

    /// <summary>Gets the tooltip of the "Pick" button of a photo that is not picked.</summary>
    public static string Viewing_PickTip => _Get(nameof(Viewing_PickTip));

    /// <summary>Gets the word of the "Pick" button next to its star icon, for a photo that is not picked.</summary>
    public static string Viewing_PickButton => _Get(nameof(Viewing_PickButton));

    /// <summary>Gets the word of the "Pick" button next to its filled star icon, for a photo that is picked.</summary>
    public static string Viewing_PickedButton => _Get(nameof(Viewing_PickedButton));

    /// <summary>Gets the place of the photo shown alone in its folder; {0} is its number, {1} the count of photos.</summary>
    public static string Viewing_Position => _Get(nameof(Viewing_Position));

    /// <summary>Gets the heading of the folder tree column, in capitals.</summary>
    public static string Viewing_FolderHeader => _Get(nameof(Viewing_FolderHeader));

    /// <summary>Gets the small label beside the heading of the photo information panel.</summary>
    public static string Viewing_InfoExif => _Get(nameof(Viewing_InfoExif));

    /// <summary>Gets the tooltip of the "Pick" button of a photo that is picked.</summary>
    public static string Viewing_UnpickTip => _Get(nameof(Viewing_UnpickTip));

    /// <summary>Gets the reason shown on the disabled "Pick" button of a read-only folder.</summary>
    public static string Viewing_PickReadOnlyReason => _Get(nameof(Viewing_PickReadOnlyReason));

    /// <summary>Gets the message shown when a "Pick" mark could not be saved.</summary>
    public static string Viewing_PickFailed => _Get(nameof(Viewing_PickFailed));

    /// <summary>Gets the text of the filter that shows only picked photos.</summary>
    public static string Viewing_PickedOnly => _Get(nameof(Viewing_PickedOnly));

    /// <summary>Gets the tooltip of the filter that shows only picked photos.</summary>
    public static string Viewing_PickedOnlyTip => _Get(nameof(Viewing_PickedOnlyTip));

    /// <summary>Gets the message shown instead of the grid when the filter is on and no photo is picked.</summary>
    public static string Viewing_EmptyNoPicked => _Get(nameof(Viewing_EmptyNoPicked));

    /// <summary>Gets the text of the delete button.</summary>
    public static string Viewing_Delete => _Get(nameof(Viewing_Delete));

    /// <summary>Gets the tooltip of the delete button.</summary>
    public static string Viewing_DeleteTip => _Get(nameof(Viewing_DeleteTip));

    /// <summary>Gets the reason shown on the disabled delete button of a drive without a Recycle Bin.</summary>
    public static string Viewing_NoRecycleBinReason => _Get(nameof(Viewing_NoRecycleBinReason));

    /// <summary>Gets the title of the question asked before a delete.</summary>
    public static string Viewing_DeleteTitle => _Get(nameof(Viewing_DeleteTitle));

    /// <summary>Gets the question asked before deleting one file; <c>{0}</c> is the file name.</summary>
    public static string Viewing_DeleteMessage => _Get(nameof(Viewing_DeleteMessage));

    /// <summary>Gets the question asked before deleting a pair; <c>{0}</c> and <c>{1}</c> are the two file names.</summary>
    public static string Viewing_DeletePairMessage => _Get(nameof(Viewing_DeletePairMessage));

    /// <summary>Gets the text of the button that confirms a delete.</summary>
    public static string Viewing_DeleteConfirm => _Get(nameof(Viewing_DeleteConfirm));

    /// <summary>Gets the message shown when files could not be moved to the Recycle Bin.</summary>
    public static string Viewing_DeleteFailed => _Get(nameof(Viewing_DeleteFailed));

    /// <summary>Gets the text of the tab that opens the editing screen.</summary>
    public static string Shell_TabEditing => _Get(nameof(Shell_TabEditing));

    /// <summary>Gets the tooltip of the tab that opens the editing screen.</summary>
    public static string Shell_TabEditingTip => _Get(nameof(Shell_TabEditingTip));

    /// <summary>Gets the reason shown on the disabled editing tab when no photo has been opened.</summary>
    public static string Shell_TabEditingNoPhoto => _Get(nameof(Shell_TabEditingNoPhoto));

    /// <summary>Gets the label of the exposure slider.</summary>
    public static string Editing_Exposure => _Get(nameof(Editing_Exposure));

    /// <summary>Gets the label of the contrast slider.</summary>
    public static string Editing_Contrast => _Get(nameof(Editing_Contrast));

    /// <summary>Gets the label of the highlights slider.</summary>
    public static string Editing_Highlights => _Get(nameof(Editing_Highlights));

    /// <summary>Gets the label of the shadows slider.</summary>
    public static string Editing_Shadows => _Get(nameof(Editing_Shadows));

    /// <summary>Gets the label of the cool and warm slider.</summary>
    public static string Editing_Warmth => _Get(nameof(Editing_Warmth));

    /// <summary>Gets the label of the green and pink slider.</summary>
    public static string Editing_Tint => _Get(nameof(Editing_Tint));

    /// <summary>Gets the label of the saturation slider.</summary>
    public static string Editing_Saturation => _Get(nameof(Editing_Saturation));

    /// <summary>Gets the label of the fade slider.</summary>
    public static string Editing_Fade => _Get(nameof(Editing_Fade));

    /// <summary>Gets the label of the vignette slider.</summary>
    public static string Editing_Vignette => _Get(nameof(Editing_Vignette));

    /// <summary>Gets the label of the grain slider.</summary>
    public static string Editing_Grain => _Get(nameof(Editing_Grain));

    /// <summary>Gets the tooltip of every slider, which tells how to bring it back to its default.</summary>
    public static string Editing_SliderHint => _Get(nameof(Editing_SliderHint));

    /// <summary>Gets the tooltip of the number box next to a slider, which tells how to type or step a value.</summary>
    public static string Editing_SliderInputHint => _Get(nameof(Editing_SliderInputHint));

    /// <summary>Gets the tooltip of the button that brings a slider back to its default.</summary>
    public static string Editing_SliderResetTip => _Get(nameof(Editing_SliderResetTip));

    /// <summary>Gets the tooltip of the dimmed reset button of a slider already at its default.</summary>
    public static string Editing_SliderAtDefault => _Get(nameof(Editing_SliderAtDefault));

    /// <summary>Gets the tooltip of the button that brings the preset intensity back to 100 %.</summary>
    public static string Editing_StrengthResetTip => _Get(nameof(Editing_StrengthResetTip));

    /// <summary>Gets the tooltip of the dimmed reset button of the preset intensity already at 100 %.</summary>
    public static string Editing_StrengthAtFull => _Get(nameof(Editing_StrengthAtFull));

    /// <summary>Gets the text of the button that opens crop mode.</summary>
    public static string Editing_Crop => _Get(nameof(Editing_Crop));

    /// <summary>Gets the tooltip of the button that opens crop mode.</summary>
    public static string Editing_CropHint => _Get(nameof(Editing_CropHint));

    /// <summary>Gets the title of the crop panel.</summary>
    public static string Editing_CropTitle => _Get(nameof(Editing_CropTitle));

    /// <summary>Gets the label of the free crop shape.</summary>
    public static string Editing_AspectFree => _Get(nameof(Editing_AspectFree));

    /// <summary>Gets the label of the crop shape that keeps the ratio of the photo.</summary>
    public static string Editing_AspectOriginal => _Get(nameof(Editing_AspectOriginal));

    /// <summary>Gets the label of the square crop shape.</summary>
    public static string Editing_AspectSquare => _Get(nameof(Editing_AspectSquare));

    /// <summary>Gets the label of the 4:5 crop shape.</summary>
    public static string Editing_Aspect4x5 => _Get(nameof(Editing_Aspect4x5));

    /// <summary>Gets the label of the 3:2 crop shape.</summary>
    public static string Editing_Aspect3x2 => _Get(nameof(Editing_Aspect3x2));

    /// <summary>Gets the label of the 16:9 crop shape.</summary>
    public static string Editing_Aspect16x9 => _Get(nameof(Editing_Aspect16x9));

    /// <summary>Gets the label of the 9:16 crop shape.</summary>
    public static string Editing_Aspect9x16 => _Get(nameof(Editing_Aspect9x16));

    /// <summary>Gets the text of the button that swaps the crop frame between landscape and portrait.</summary>
    public static string Editing_FlipAspect => _Get(nameof(Editing_FlipAspect));

    /// <summary>Gets the tooltip of the button that swaps the crop frame between landscape and portrait.</summary>
    public static string Editing_FlipAspectHint => _Get(nameof(Editing_FlipAspectHint));

    /// <summary>Gets the reason the crop frame cannot be swapped between landscape and portrait.</summary>
    public static string Editing_FlipAspectUnavailable => _Get(nameof(Editing_FlipAspectUnavailable));

    /// <summary>Gets the text of the button that turns the photo a quarter turn.</summary>
    public static string Editing_Rotate => _Get(nameof(Editing_Rotate));

    /// <summary>Gets the tooltip of the button that turns the photo a quarter turn.</summary>
    public static string Editing_RotateHint => _Get(nameof(Editing_RotateHint));

    /// <summary>Gets the label of the straighten slider.</summary>
    public static string Editing_Straighten => _Get(nameof(Editing_Straighten));

    /// <summary>Gets the note under the straighten slider.</summary>
    public static string Editing_StraightenNote => _Get(nameof(Editing_StraightenNote));

    /// <summary>Gets the text of the button that leaves crop mode without keeping its changes.</summary>
    public static string Editing_CropCancel => _Get(nameof(Editing_CropCancel));

    /// <summary>Gets the tooltip of the button that leaves crop mode without keeping its changes.</summary>
    public static string Editing_CropCancelHint => _Get(nameof(Editing_CropCancelHint));

    /// <summary>Gets the text of the button that keeps the changes of crop mode.</summary>
    public static string Editing_CropDone => _Get(nameof(Editing_CropDone));

    /// <summary>Gets the tooltip of the button that keeps the changes of crop mode.</summary>
    public static string Editing_CropDoneHint => _Get(nameof(Editing_CropDoneHint));

    /// <summary>Gets the text of the button that goes back to the viewing screen.</summary>
    public static string Editing_BackToViewing => _Get(nameof(Editing_BackToViewing));

    /// <summary>Gets the tooltip of the button that goes back to the viewing screen.</summary>
    public static string Editing_BackToViewingTip => _Get(nameof(Editing_BackToViewingTip));

    /// <summary>Gets the title of the photo being edited; <c>{0}</c> is the file name, <c>{1}</c> its place, <c>{2}</c> the number of photos.</summary>
    public static string Editing_PhotoTitle => _Get(nameof(Editing_PhotoTitle));

    /// <summary>Gets the tooltip of the button that opens the previous photo.</summary>
    public static string Editing_PreviousHint => _Get(nameof(Editing_PreviousHint));

    /// <summary>Gets the tooltip of the button that opens the next photo.</summary>
    public static string Editing_NextHint => _Get(nameof(Editing_NextHint));

    /// <summary>Gets the reason shown on the disabled "previous photo" button at the first photo.</summary>
    public static string Editing_FirstPhotoReason => _Get(nameof(Editing_FirstPhotoReason));

    /// <summary>Gets the reason shown on the disabled "next photo" button at the last photo.</summary>
    public static string Editing_LastPhotoReason => _Get(nameof(Editing_LastPhotoReason));

    /// <summary>Gets the text of the undo button.</summary>
    public static string Editing_Undo => _Get(nameof(Editing_Undo));

    /// <summary>Gets the tooltip of the undo button.</summary>
    public static string Editing_UndoHint => _Get(nameof(Editing_UndoHint));

    /// <summary>Gets the reason shown on the disabled undo button.</summary>
    public static string Editing_NothingToUndo => _Get(nameof(Editing_NothingToUndo));

    /// <summary>Gets the text of the redo button.</summary>
    public static string Editing_Redo => _Get(nameof(Editing_Redo));

    /// <summary>Gets the tooltip of the redo button.</summary>
    public static string Editing_RedoHint => _Get(nameof(Editing_RedoHint));

    /// <summary>Gets the reason shown on the disabled redo button.</summary>
    public static string Editing_NothingToRedo => _Get(nameof(Editing_NothingToRedo));

    /// <summary>Gets the text of the button held to see the original photo, also shown on the photo meanwhile.</summary>
    public static string Editing_Original => _Get(nameof(Editing_Original));

    /// <summary>Gets the tooltip of the button held to see the original photo.</summary>
    public static string Editing_OriginalHint => _Get(nameof(Editing_OriginalHint));

    /// <summary>Gets the reason shown on the disabled original and reset buttons of a photo not edited yet.</summary>
    public static string Editing_NotEditedReason => _Get(nameof(Editing_NotEditedReason));

    /// <summary>Gets the text of the button that brings every slider back to its default.</summary>
    public static string Editing_Reset => _Get(nameof(Editing_Reset));

    /// <summary>Gets the tooltip of the button that brings every slider back to its default.</summary>
    public static string Editing_ResetHint => _Get(nameof(Editing_ResetHint));

    /// <summary>Gets the note telling that edits are saved on their own.</summary>
    public static string Editing_AutoSave => _Get(nameof(Editing_AutoSave));

    /// <summary>Gets the tooltip of the note telling that edits are saved on their own.</summary>
    public static string Editing_AutoSaveTip => _Get(nameof(Editing_AutoSaveTip));

    /// <summary>Gets the reason a photo that is not a JPEG cannot be edited.</summary>
    public static string Editing_OnlyJpegReason => _Get(nameof(Editing_OnlyJpegReason));

    /// <summary>Gets the reason a photo on a memory card cannot be edited.</summary>
    public static string Editing_OnCardReason => _Get(nameof(Editing_OnCardReason));

    /// <summary>Gets the reason a photo in a read-only folder cannot be edited.</summary>
    public static string Editing_ReadOnlyReason => _Get(nameof(Editing_ReadOnlyReason));

    /// <summary>Gets the message shown when an edit could not be saved.</summary>
    public static string Editing_SaveFailed => _Get(nameof(Editing_SaveFailed));

    /// <summary>Gets the message shown while an edit that could not be saved over the network is retried.</summary>
    public static string Editing_SaveRetrying => _Get(nameof(Editing_SaveRetrying));

    /// <summary>Gets the title of the box that asks before quitting with unsaved edits.</summary>
    public static string Editing_UnsavedOnExitTitle => _Get(nameof(Editing_UnsavedOnExitTitle));

    /// <summary>Gets the text of the box that asks before quitting with unsaved edits; <c>{0}</c> is the number of photos.</summary>
    public static string Editing_UnsavedOnExitMessage => _Get(nameof(Editing_UnsavedOnExitMessage));

    /// <summary>Gets the label of the button that quits although edits are unsaved.</summary>
    public static string Editing_UnsavedOnExitConfirm => _Get(nameof(Editing_UnsavedOnExitConfirm));

    /// <summary>Gets the hint added to a failed export that touched the network.</summary>
    public static string Export_NetworkHint => _Get(nameof(Export_NetworkHint));

    /// <summary>Gets the message shown in a grid cell whose photo could not be read over the network.</summary>
    public static string Viewing_NetworkReadFailed => _Get(nameof(Viewing_NetworkReadFailed));

    /// <summary>Gets the message shown instead of a photo that cannot be opened.</summary>
    public static string Editing_CannotOpen => _Get(nameof(Editing_CannotOpen));

    /// <summary>Gets the message shown on the editing screen before any photo was opened.</summary>
    public static string Editing_NoPhoto => _Get(nameof(Editing_NoPhoto));

    /// <summary>Gets the label of the preset intensity slider.</summary>
    public static string Editing_PresetStrength => _Get(nameof(Editing_PresetStrength));

    /// <summary>Gets the format of the preset intensity value; {0} is the percentage.</summary>
    public static string Editing_PresetStrengthValue => _Get(nameof(Editing_PresetStrengthValue));

    /// <summary>Gets the tooltip of the preset intensity slider.</summary>
    public static string Editing_StrengthHint => _Get(nameof(Editing_StrengthHint));

    /// <summary>Gets the reason the preset intensity slider is disabled when no preset is in use.</summary>
    public static string Editing_StrengthDisabled => _Get(nameof(Editing_StrengthDisabled));

    /// <summary>Gets the text of the button that saves the sliders as a new preset.</summary>
    public static string Editing_SavePreset => _Get(nameof(Editing_SavePreset));

    /// <summary>Gets the tooltip of the button that saves the sliders as a new preset.</summary>
    public static string Editing_SavePresetHint => _Get(nameof(Editing_SavePresetHint));

    /// <summary>Gets the reason a preset cannot be saved while every slider is at its default.</summary>
    public static string Editing_NothingToSave => _Get(nameof(Editing_NothingToSave));

    /// <summary>Gets the tooltip of the menu that exports and imports presets.</summary>
    public static string Editing_PresetFileMenuHint => _Get(nameof(Editing_PresetFileMenuHint));

    /// <summary>Gets the name of the built-in preset "Clear".</summary>
    public static string Preset_Clear => _Get(nameof(Preset_Clear));

    /// <summary>Gets the name of the built-in preset "Warm".</summary>
    public static string Preset_WarmAfternoon => _Get(nameof(Preset_WarmAfternoon));

    /// <summary>Gets the name of the built-in preset "Faded".</summary>
    public static string Preset_Faded => _Get(nameof(Preset_Faded));

    /// <summary>Gets the name of the built-in preset "B&amp;W".</summary>
    public static string Preset_BlackAndWhite => _Get(nameof(Preset_BlackAndWhite));

    /// <summary>Gets the tooltip of the menu of one preset.</summary>
    public static string Editing_PresetMenuHint => _Get(nameof(Editing_PresetMenuHint));

    /// <summary>Gets the menu item that renames a preset.</summary>
    public static string Editing_PresetRename => _Get(nameof(Editing_PresetRename));

    /// <summary>Gets the menu item that updates a preset from the photo.</summary>
    public static string Editing_PresetUpdate => _Get(nameof(Editing_PresetUpdate));

    /// <summary>Gets the tooltip of the menu item that updates a preset from the photo.</summary>
    public static string Editing_PresetUpdateHint => _Get(nameof(Editing_PresetUpdateHint));

    /// <summary>Gets the reason a preset cannot be updated while every slider is at its default.</summary>
    public static string Editing_PresetUpdateDefault => _Get(nameof(Editing_PresetUpdateDefault));

    /// <summary>Gets the menu item that deletes a preset.</summary>
    public static string Editing_PresetDelete => _Get(nameof(Editing_PresetDelete));

    /// <summary>Gets the menu item that exports the presets to a file.</summary>
    public static string Editing_PresetExport => _Get(nameof(Editing_PresetExport));

    /// <summary>Gets the menu item that imports presets from a file.</summary>
    public static string Editing_PresetImport => _Get(nameof(Editing_PresetImport));

    /// <summary>Gets the title of the box that names a new preset.</summary>
    public static string Editing_NewPresetTitle => _Get(nameof(Editing_NewPresetTitle));

    /// <summary>Gets the title of the box that renames a preset.</summary>
    public static string Editing_RenamePresetTitle => _Get(nameof(Editing_RenamePresetTitle));

    /// <summary>Gets the label of the preset name field.</summary>
    public static string Editing_PresetNameLabel => _Get(nameof(Editing_PresetNameLabel));

    /// <summary>Gets the note under the name field that tells what a new preset keeps.</summary>
    public static string Editing_NewPresetNote => _Get(nameof(Editing_NewPresetNote));

    /// <summary>Gets the text of the button that saves the preset name.</summary>
    public static string Editing_PresetNameSave => _Get(nameof(Editing_PresetNameSave));

    /// <summary>Gets the message shown when a preset name is empty.</summary>
    public static string Editing_PresetEmptyName => _Get(nameof(Editing_PresetEmptyName));

    /// <summary>Gets the message shown when a preset name is longer than 40 characters.</summary>
    public static string Editing_PresetNameTooLong => _Get(nameof(Editing_PresetNameTooLong));

    /// <summary>Gets the message shown when another preset has the same name.</summary>
    public static string Editing_PresetDuplicateName => _Get(nameof(Editing_PresetDuplicateName));

    /// <summary>Gets the message shown when a preset no longer exists or is built in.</summary>
    public static string Editing_PresetNotFound => _Get(nameof(Editing_PresetNotFound));

    /// <summary>Gets the message shown when a preset file is not valid.</summary>
    public static string Editing_PresetInvalidFile => _Get(nameof(Editing_PresetInvalidFile));

    /// <summary>Gets the message shown when the list of presets could not be written.</summary>
    public static string Editing_PresetWriteFailed => _Get(nameof(Editing_PresetWriteFailed));

    /// <summary>Gets the message shown after a preset was saved; {0} is its name.</summary>
    public static string Editing_PresetSaved => _Get(nameof(Editing_PresetSaved));

    /// <summary>Gets the message shown after a preset was updated; {0} is its name.</summary>
    public static string Editing_PresetUpdated => _Get(nameof(Editing_PresetUpdated));

    /// <summary>Gets the message shown after a preset was renamed; {0} is the new name.</summary>
    public static string Editing_PresetRenamed => _Get(nameof(Editing_PresetRenamed));

    /// <summary>Gets the message shown after a preset was deleted; {0} is its name.</summary>
    public static string Editing_PresetDeleted => _Get(nameof(Editing_PresetDeleted));

    /// <summary>Gets the title of the question before a preset is deleted.</summary>
    public static string Editing_DeletePresetTitle => _Get(nameof(Editing_DeletePresetTitle));

    /// <summary>Gets the question before a preset is deleted; {0} is its name.</summary>
    public static string Editing_DeletePresetMessage => _Get(nameof(Editing_DeletePresetMessage));

    /// <summary>Gets the button that confirms deleting a preset.</summary>
    public static string Editing_DeletePresetConfirm => _Get(nameof(Editing_DeletePresetConfirm));

    /// <summary>Gets the message shown when there is no user-made preset to export.</summary>
    public static string Editing_NothingToExport => _Get(nameof(Editing_NothingToExport));

    /// <summary>Gets the message shown after presets were exported; {0} is how many, {1} the file.</summary>
    public static string Editing_PresetsExported => _Get(nameof(Editing_PresetsExported));

    /// <summary>Gets the message shown when the preset file could not be written.</summary>
    public static string Editing_PresetExportFailed => _Get(nameof(Editing_PresetExportFailed));

    /// <summary>Gets the message shown after presets were imported; {0} is the file.</summary>
    public static string Editing_PresetsImported => _Get(nameof(Editing_PresetsImported));

    /// <summary>Gets the message shown when a folder has no preset file; {0} is the file name looked for.</summary>
    public static string Editing_PresetFileMissing => _Get(nameof(Editing_PresetFileMissing));

    /// <summary>Gets the message shown when the preset file could not be read.</summary>
    public static string Editing_PresetImportFailed => _Get(nameof(Editing_PresetImportFailed));

    /// <summary>Gets the text of the export button of the editing screen.</summary>
    public static string Editing_Export => _Get(nameof(Editing_Export));

    /// <summary>Gets the tooltip of the export button of the editing screen when it can be used.</summary>
    public static string Editing_ExportTip => _Get(nameof(Editing_ExportTip));

    /// <summary>Gets the text of the button that writes the edit into the photo file.</summary>
    public static string Editing_SaveOriginal => _Get(nameof(Editing_SaveOriginal));

    /// <summary>Gets the tooltip of the button that writes the edit into the photo file.</summary>
    public static string Editing_SaveOriginalTip => _Get(nameof(Editing_SaveOriginalTip));

    /// <summary>Gets the reason shown when the edit is the default one and there is nothing to write.</summary>
    public static string Editing_SaveOriginalNothing => _Get(nameof(Editing_SaveOriginalNothing));

    /// <summary>Gets the title of the question asked before the edit is written into the photo file.</summary>
    public static string Editing_SaveOriginalTitle => _Get(nameof(Editing_SaveOriginalTitle));

    /// <summary>Gets the question asked before the edit is written into the photo file; {0} is the file name.</summary>
    public static string Editing_SaveOriginalMessage => _Get(nameof(Editing_SaveOriginalMessage));

    /// <summary>Gets the text of the button that confirms writing the edit into the photo file.</summary>
    public static string Editing_SaveOriginalConfirm => _Get(nameof(Editing_SaveOriginalConfirm));

    /// <summary>Gets the text shown while the edit is being written into the photo file.</summary>
    public static string Editing_SaveOriginalBusy => _Get(nameof(Editing_SaveOriginalBusy));

    /// <summary>Gets the message shown when the edit was written into the photo file.</summary>
    public static string Editing_SaveOriginalDone => _Get(nameof(Editing_SaveOriginalDone));

    /// <summary>Gets the message shown when the edit could not be written into the photo file.</summary>
    public static string Editing_SaveOriginalFailed => _Get(nameof(Editing_SaveOriginalFailed));

    /// <summary>Gets the text of the button that brings the first original back.</summary>
    public static string Editing_RestoreOriginal => _Get(nameof(Editing_RestoreOriginal));

    /// <summary>Gets the title of the question asked before the first original is brought back.</summary>
    public static string Editing_RestoreOriginalTitle => _Get(nameof(Editing_RestoreOriginalTitle));

    /// <summary>Gets the question asked before the first original is brought back; {0} is the file name.</summary>
    public static string Editing_RestoreOriginalMessage => _Get(nameof(Editing_RestoreOriginalMessage));

    /// <summary>Gets the message shown when the first original was brought back.</summary>
    public static string Editing_RestoreOriginalDone => _Get(nameof(Editing_RestoreOriginalDone));

    /// <summary>Gets the reason shown when there is no first original to bring back.</summary>
    public static string Editing_NoBackupReason => _Get(nameof(Editing_NoBackupReason));

    /// <summary>Gets the text of the button that chooses every photo of the grid.</summary>
    public static string Viewing_SelectAll => _Get(nameof(Viewing_SelectAll));

    /// <summary>Gets the tooltip of the button that chooses every photo of the grid.</summary>
    public static string Viewing_SelectAllTip => _Get(nameof(Viewing_SelectAllTip));

    /// <summary>Gets the reason the selection buttons are disabled when the grid has no photo.</summary>
    public static string Viewing_NoPhotosReason => _Get(nameof(Viewing_NoPhotosReason));

    /// <summary>Gets the text of the button that chooses every picked photo.</summary>
    public static string Viewing_SelectPicked => _Get(nameof(Viewing_SelectPicked));

    /// <summary>Gets the tooltip of the button that chooses every picked photo.</summary>
    public static string Viewing_SelectPickedTip => _Get(nameof(Viewing_SelectPickedTip));

    /// <summary>Gets the reason the button that chooses every picked photo is disabled.</summary>
    public static string Viewing_NoPickedReason => _Get(nameof(Viewing_NoPickedReason));

    /// <summary>Gets the tooltip of the tick box of a cell.</summary>
    public static string Viewing_SelectCellTip => _Get(nameof(Viewing_SelectCellTip));

    /// <summary>Gets the text of the bar of the chosen photos; {0} is their number.</summary>
    public static string Viewing_SelectionCount => _Get(nameof(Viewing_SelectionCount));

    /// <summary>Gets the text of the button that chooses no photo.</summary>
    public static string Viewing_ClearSelection => _Get(nameof(Viewing_ClearSelection));

    /// <summary>Gets the tooltip of the button that chooses no photo.</summary>
    public static string Viewing_ClearSelectionTip => _Get(nameof(Viewing_ClearSelectionTip));

    /// <summary>Gets the text of the button of the bar that applies a preset to the chosen photos.</summary>
    public static string Viewing_BatchApply => _Get(nameof(Viewing_BatchApply));

    /// <summary>Gets the tooltip of the button that applies a preset to the chosen photos when it can be used.</summary>
    public static string Viewing_BatchApplyTip => _Get(nameof(Viewing_BatchApplyTip));

    /// <summary>Gets the reason a preset cannot be applied to photos of a read-only folder.</summary>
    public static string Viewing_BatchReadOnlyReason => _Get(nameof(Viewing_BatchReadOnlyReason));

    /// <summary>Gets the reason the batch buttons are disabled while a batch is being applied or undone.</summary>
    public static string Viewing_BatchBusyReason => _Get(nameof(Viewing_BatchBusyReason));

    /// <summary>Gets the text of the button of the bar that exports the chosen photos.</summary>
    public static string Viewing_Export => _Get(nameof(Viewing_Export));

    /// <summary>Gets the tooltip of the button that exports the chosen photos when it can be used.</summary>
    public static string Viewing_ExportTip => _Get(nameof(Viewing_ExportTip));

    /// <summary>Gets the title of the batch box; {0} is the number of JPEG photos.</summary>
    public static string Viewing_BatchTitle => _Get(nameof(Viewing_BatchTitle));

    /// <summary>Gets the label of the intensity slider of the batch box.</summary>
    public static string Viewing_BatchStrength => _Get(nameof(Viewing_BatchStrength));

    /// <summary>Gets the intensity of the batch box as a percentage; {0} is the number.</summary>
    public static string Viewing_BatchStrengthValue => _Get(nameof(Viewing_BatchStrengthValue));

    /// <summary>Gets the line of the batch box that says what applying a preset does.</summary>
    public static string Viewing_BatchNote => _Get(nameof(Viewing_BatchNote));

    /// <summary>Gets the line of the batch box that counts the skipped photos; {0} is their number.</summary>
    public static string Viewing_BatchSkipNote => _Get(nameof(Viewing_BatchSkipNote));

    /// <summary>Gets the text of the button that applies the preset; {0} is the number of photos.</summary>
    public static string Viewing_BatchConfirm => _Get(nameof(Viewing_BatchConfirm));

    /// <summary>Gets the reason the apply button is disabled when no chosen photo is a JPEG.</summary>
    public static string Viewing_BatchNoJpegReason => _Get(nameof(Viewing_BatchNoJpegReason));

    /// <summary>Gets the reason the apply button is disabled before a preset is chosen.</summary>
    public static string Viewing_BatchNoPresetReason => _Get(nameof(Viewing_BatchNoPresetReason));

    /// <summary>Gets the result of a batch; {0} is the preset, {1} applied, {2} skipped, {3} failed.</summary>
    public static string Viewing_BatchDone => _Get(nameof(Viewing_BatchDone));

    /// <summary>Gets the message shown when a batch or its undo could not run.</summary>
    public static string Viewing_BatchFailed => _Get(nameof(Viewing_BatchFailed));

    /// <summary>Gets the text of the button that undoes the last batch.</summary>
    public static string Viewing_BatchUndo => _Get(nameof(Viewing_BatchUndo));

    /// <summary>Gets the tooltip of the button that undoes the last batch; {0} is the number of photos.</summary>
    public static string Viewing_BatchUndoTip => _Get(nameof(Viewing_BatchUndoTip));

    /// <summary>Gets the result of undoing the last batch; {0} is the number of photos.</summary>
    public static string Viewing_BatchUndone => _Get(nameof(Viewing_BatchUndone));

    /// <summary>Gets the tooltip of the button that hides a result strip.</summary>
    public static string Viewing_CloseMessageTip => _Get(nameof(Viewing_CloseMessageTip));

    /// <summary>Gets the title of the export box; {0} is the number of photos.</summary>
    public static string Export_Title => _Get(nameof(Export_Title));

    /// <summary>Gets the label of the quality slider of the export box.</summary>
    public static string Export_Quality => _Get(nameof(Export_Quality));

    /// <summary>Gets the label of the long edge choice of the export box.</summary>
    public static string Export_Size => _Get(nameof(Export_Size));

    /// <summary>Gets the long edge choice that keeps the size of the photo.</summary>
    public static string Export_SizeOriginal => _Get(nameof(Export_SizeOriginal));

    /// <summary>Gets the long edge choice of 4096 pixels.</summary>
    public static string Export_Size4096 => _Get(nameof(Export_Size4096));

    /// <summary>Gets the long edge choice of 2048 pixels.</summary>
    public static string Export_Size2048 => _Get(nameof(Export_Size2048));

    /// <summary>Gets the long edge choice of 1080 pixels.</summary>
    public static string Export_Size1080 => _Get(nameof(Export_Size1080));

    /// <summary>Gets the line under the long edge choice.</summary>
    public static string Export_SizeNote => _Get(nameof(Export_SizeNote));

    /// <summary>Gets the label of the target choice of the export box.</summary>
    public static string Export_Target => _Get(nameof(Export_Target));

    /// <summary>Gets the target choice of the "Xuat" folder next to each photo.</summary>
    public static string Export_TargetSubfolder => _Get(nameof(Export_TargetSubfolder));

    /// <summary>Gets the target choice of a folder the user chooses.</summary>
    public static string Export_TargetCustom => _Get(nameof(Export_TargetCustom));

    /// <summary>Gets the text shown in place of the chosen folder before one is chosen.</summary>
    public static string Export_NoFolder => _Get(nameof(Export_NoFolder));

    /// <summary>Gets the text of the button that chooses the target folder.</summary>
    public static string Export_PickFolder => _Get(nameof(Export_PickFolder));

    /// <summary>Gets the tooltip of the button that chooses the target folder.</summary>
    public static string Export_PickFolderTip => _Get(nameof(Export_PickFolderTip));

    /// <summary>Gets the reason a target folder on a memory card is refused.</summary>
    public static string Export_TargetOnCard => _Get(nameof(Export_TargetOnCard));

    /// <summary>Gets the reason the start button waits while the chosen folder is checked.</summary>
    public static string Export_CheckingFolder => _Get(nameof(Export_CheckingFolder));

    /// <summary>Gets the label of the switch that keeps the GPS position.</summary>
    public static string Export_KeepGps => _Get(nameof(Export_KeepGps));

    /// <summary>Gets the text of the button that starts the export; {0} is the number of photos.</summary>
    public static string Export_Start => _Get(nameof(Export_Start));

    /// <summary>Gets the tooltip of the button that starts the export when it can be used.</summary>
    public static string Export_StartTip => _Get(nameof(Export_StartTip));

    /// <summary>Gets the reason the start button is disabled before a target folder is chosen.</summary>
    public static string Export_NeedFolderReason => _Get(nameof(Export_NeedFolderReason));

    /// <summary>Gets the reason the export buttons are disabled while an export runs.</summary>
    public static string Export_BusyReason => _Get(nameof(Export_BusyReason));

    /// <summary>Gets the progress of the export; {0} is the number done, {1} the total.</summary>
    public static string Export_Running => _Get(nameof(Export_Running));

    /// <summary>Gets the text of the button that cancels the export.</summary>
    public static string Export_Cancel => _Get(nameof(Export_Cancel));

    /// <summary>Gets the tooltip of the button that cancels the export.</summary>
    public static string Export_CancelTip => _Get(nameof(Export_CancelTip));

    /// <summary>Gets the result of an export; {0} exported, {1} total, {2} the place, {3} the seconds taken.</summary>
    public static string Export_Done => _Get(nameof(Export_Done));

    /// <summary>Gets the words put before the result of a cancelled export.</summary>
    public static string Export_Cancelled => _Get(nameof(Export_Cancelled));

    /// <summary>Gets the part of the result that names failed photos; {0} is their number, {1} their names.</summary>
    public static string Export_FailedSome => _Get(nameof(Export_FailedSome));

    /// <summary>Gets the message shown when the export could not run at all.</summary>
    public static string Export_RunFailed => _Get(nameof(Export_RunFailed));

    /// <summary>Gets the place named in the result when photos of several folders went to their "Xuat" folders.</summary>
    public static string Export_PlaceSubfolder => _Get(nameof(Export_PlaceSubfolder));

    /// <summary>
    /// Chooses the culture the app runs in from the language setting.
    /// </summary>
    /// <param name="language">The value of <see cref="AppSettings.Language"/>.</param>
    /// <param name="installed">The culture of the installed Windows UI.</param>
    /// <returns>The culture named by <paramref name="language"/>, or <paramref name="installed"/> when it is empty, <c>"auto"</c> or not a valid culture name.</returns>
    public static CultureInfo ResolveCulture(string language, CultureInfo installed)
    {
        if (string.IsNullOrEmpty(language) || string.Equals(language, _Auto, StringComparison.OrdinalIgnoreCase))
        {
            return installed;
        }

        try
        {
            return CultureInfo.GetCultureInfo(language, predefinedOnly: true);
        }
        catch (Exception ex) when (ex is CultureNotFoundException or ArgumentException)
        {
            // A setting edited by hand or written by a newer version must not stop the app from starting.
            return installed;
        }
    }

    /// <summary>Gets the text of the button that opens the settings screen.</summary>
    public static string Shell_TabSettings => _Get(nameof(Shell_TabSettings));

    /// <summary>Gets the tooltip of the button that opens the settings screen.</summary>
    public static string Shell_TabSettingsTip => _Get(nameof(Shell_TabSettingsTip));

    /// <summary>Gets the short version label of the top bar; <c>{0}</c> is the version with three numbers.</summary>
    public static string Shell_VersionBadge => _Get(nameof(Shell_VersionBadge));

    /// <summary>Gets the title of the settings screen.</summary>
    public static string Settings_Title => _Get(nameof(Settings_Title));

    /// <summary>Gets the title of the default target folder setting.</summary>
    public static string Settings_TargetTitle => _Get(nameof(Settings_TargetTitle));

    /// <summary>Gets the sentence shown while no default target folder is chosen.</summary>
    public static string Settings_NoTarget => _Get(nameof(Settings_NoTarget));

    /// <summary>Gets the text of a button that changes a setting.</summary>
    public static string Settings_Change => _Get(nameof(Settings_Change));

    /// <summary>Gets the tooltip of the button that chooses the default target folder.</summary>
    public static string Settings_PickTargetTip => _Get(nameof(Settings_PickTargetTip));

    /// <summary>Gets the title of the folder template setting.</summary>
    public static string Settings_TemplateTitle => _Get(nameof(Settings_TemplateTitle));

    /// <summary>Gets the line about saved templates; {0} saved, {1} the most, {2} the template in use.</summary>
    public static string Settings_TemplateSummary => _Get(nameof(Settings_TemplateSummary));

    /// <summary>Gets the text of the button that opens the template editor.</summary>
    public static string Settings_EditTemplate => _Get(nameof(Settings_EditTemplate));

    /// <summary>Gets the tooltip of the button that opens the template editor.</summary>
    public static string Settings_EditTemplateTip => _Get(nameof(Settings_EditTemplateTip));

    /// <summary>Gets the title of the camera names setting.</summary>
    public static string Settings_CameraTitle => _Get(nameof(Settings_CameraTitle));

    /// <summary>Gets the line that explains camera names.</summary>
    public static string Settings_CameraNote => _Get(nameof(Settings_CameraNote));

    /// <summary>Gets the sentence shown while no camera has a name.</summary>
    public static string Settings_CameraEmpty => _Get(nameof(Settings_CameraEmpty));

    /// <summary>Gets the line that names the model of a camera row; {0} is the model.</summary>
    public static string Settings_CameraModel => _Get(nameof(Settings_CameraModel));

    /// <summary>Gets the tooltip of the name box of a camera row; {0} is the model.</summary>
    public static string Settings_CameraNameTip => _Get(nameof(Settings_CameraNameTip));

    /// <summary>Gets the text of the button that removes a camera name.</summary>
    public static string Settings_CameraRemove => _Get(nameof(Settings_CameraRemove));

    /// <summary>Gets the tooltip of the button that removes a camera name.</summary>
    public static string Settings_CameraRemoveTip => _Get(nameof(Settings_CameraRemoveTip));

    /// <summary>Gets the hint of the box where a new camera model is typed.</summary>
    public static string Settings_CameraNewModel => _Get(nameof(Settings_CameraNewModel));

    /// <summary>Gets the hint of the box where the name of a new camera is typed.</summary>
    public static string Settings_CameraNewName => _Get(nameof(Settings_CameraNewName));

    /// <summary>Gets the text of the button that adds a camera name.</summary>
    public static string Settings_CameraAdd => _Get(nameof(Settings_CameraAdd));

    /// <summary>Gets the tooltip of the button that adds a camera name.</summary>
    public static string Settings_CameraAddTip => _Get(nameof(Settings_CameraAddTip));

    /// <summary>Gets the title of the export choices setting.</summary>
    public static string Settings_ExportTitle => _Get(nameof(Settings_ExportTitle));

    /// <summary>Gets the line that explains the export choices.</summary>
    public static string Settings_ExportNote => _Get(nameof(Settings_ExportNote));

    /// <summary>Gets the title of the default app setting.</summary>
    public static string Settings_DefaultAppTitle => _Get(nameof(Settings_DefaultAppTitle));

    /// <summary>Gets the line that explains the default app setting.</summary>
    public static string Settings_DefaultAppNote => _Get(nameof(Settings_DefaultAppNote));

    /// <summary>Gets the text of the button that opens the default apps page of the system.</summary>
    public static string Settings_DefaultAppOpen => _Get(nameof(Settings_DefaultAppOpen));

    /// <summary>Gets the tooltip of the button that opens the default apps page of the system.</summary>
    public static string Settings_DefaultAppOpenTip => _Get(nameof(Settings_DefaultAppOpenTip));

    /// <summary>Gets the title of the setting that opens the import screen when a card is inserted.</summary>
    public static string Settings_AutoOpenTitle => _Get(nameof(Settings_AutoOpenTitle));

    /// <summary>Gets the line that explains opening the import screen when a card is inserted.</summary>
    public static string Settings_AutoOpenNote => _Get(nameof(Settings_AutoOpenNote));

    /// <summary>Gets the title of the language setting.</summary>
    public static string Settings_LanguageTitle => _Get(nameof(Settings_LanguageTitle));

    /// <summary>Gets the line that says a new language applies when the app opens again.</summary>
    public static string Settings_LanguageNote => _Get(nameof(Settings_LanguageNote));

    /// <summary>Gets the language choice that follows Windows.</summary>
    public static string Settings_LanguageAuto => _Get(nameof(Settings_LanguageAuto));

    /// <summary>Gets the language choice for Vietnamese, written in Vietnamese.</summary>
    public static string Settings_LanguageVi => _Get(nameof(Settings_LanguageVi));

    /// <summary>Gets the name of the English choice in the language box, written in English.</summary>
    public static string Settings_LanguageEn => _Get(nameof(Settings_LanguageEn));

    /// <summary>Gets the sentence shown when settings cannot be saved; {0} is the error message.</summary>
    public static string Settings_SaveFailed => _Get(nameof(Settings_SaveFailed));

    /// <summary>Gets the line at the end of the settings screen; {0} is the app version.</summary>
    public static string Settings_Version => _Get(nameof(Settings_Version));

    /// <summary>Gets the button that copies the app version to the clipboard.</summary>
    public static string Settings_CopyVersion => _Get(nameof(Settings_CopyVersion));

    /// <summary>Gets the heading of the hidden data block of the settings screen.</summary>
    public static string Settings_HiddenDataTitle => _Get(nameof(Settings_HiddenDataTitle));

    /// <summary>Gets the note that says where the hidden data is kept.</summary>
    public static string Settings_HiddenDataNote => _Get(nameof(Settings_HiddenDataNote));

    /// <summary>Gets the line shown while the hidden data is being counted.</summary>
    public static string Settings_HiddenDataCounting => _Get(nameof(Settings_HiddenDataCounting));

    /// <summary>Gets the count line; {0} folders, {1} edits, {2} Pick lists, {3} saved originals, {4} size.</summary>
    public static string Settings_HiddenDataSummary => _Get(nameof(Settings_HiddenDataSummary));

    /// <summary>Gets the line shown when there is no hidden data.</summary>
    public static string Settings_HiddenDataEmpty => _Get(nameof(Settings_HiddenDataEmpty));

    /// <summary>Gets the button that deletes the hidden data.</summary>
    public static string Settings_HiddenDataClear => _Get(nameof(Settings_HiddenDataClear));

    /// <summary>Gets the title of the confirmation box.</summary>
    public static string Settings_HiddenDataConfirmTitle => _Get(nameof(Settings_HiddenDataConfirmTitle));

    /// <summary>Gets the question of the confirmation box; {0} folders, {1} edits, {2} Pick lists.</summary>
    public static string Settings_HiddenDataConfirmMessage => _Get(nameof(Settings_HiddenDataConfirmMessage));

    /// <summary>Gets the warning about saved originals; {0} is how many.</summary>
    public static string Settings_HiddenDataConfirmOriginals => _Get(nameof(Settings_HiddenDataConfirmOriginals));

    /// <summary>Gets the confirm button of the confirmation box.</summary>
    public static string Settings_HiddenDataConfirm => _Get(nameof(Settings_HiddenDataConfirm));

    /// <summary>Gets the progress line while deleting; {0} done, {1} in all.</summary>
    public static string Settings_HiddenDataCleaning => _Get(nameof(Settings_HiddenDataCleaning));

    /// <summary>Gets the line shown when the deleting is done; {0} is the number of folders.</summary>
    public static string Settings_HiddenDataDone => _Get(nameof(Settings_HiddenDataDone));

    /// <summary>Gets the line about skipped items; {0} is how many.</summary>
    public static string Settings_HiddenDataSkipped => _Get(nameof(Settings_HiddenDataSkipped));

    /// <summary>Gets the heading of the default target folder block, in capitals.</summary>
    public static string Settings_TargetHeader => _Get(nameof(Settings_TargetHeader));

    /// <summary>Gets the heading of the folder template block, in capitals.</summary>
    public static string Settings_TemplateHeader => _Get(nameof(Settings_TemplateHeader));

    /// <summary>Gets the heading of the camera name block, in capitals.</summary>
    public static string Settings_CameraHeader => _Get(nameof(Settings_CameraHeader));

    /// <summary>Gets the heading of the export choices block, in capitals.</summary>
    public static string Settings_ExportHeader => _Get(nameof(Settings_ExportHeader));

    /// <summary>Gets the heading of the Windows default app block, in capitals.</summary>
    public static string Settings_DefaultAppHeader => _Get(nameof(Settings_DefaultAppHeader));

    /// <summary>Gets the heading of the block that opens the import screen when a card is inserted, in capitals.</summary>
    public static string Settings_AutoOpenHeader => _Get(nameof(Settings_AutoOpenHeader));

    /// <summary>Gets the heading of the language block, in capitals.</summary>
    public static string Settings_LanguageHeader => _Get(nameof(Settings_LanguageHeader));

    /// <summary>Gets the heading of the appearance block of the settings screen.</summary>
    public static string Settings_ThemeTitle => _Get(nameof(Settings_ThemeTitle));

    /// <summary>Gets the line that says a new appearance applies at once.</summary>
    public static string Settings_ThemeNote => _Get(nameof(Settings_ThemeNote));

    /// <summary>Gets the text shown in the appearance box while no appearance was ever chosen.</summary>
    public static string Settings_ThemeUnset => _Get(nameof(Settings_ThemeUnset));

    /// <summary>Gets the appearance choice for the default colors in light mode.</summary>
    public static string Settings_ThemeDefaultLight => _Get(nameof(Settings_ThemeDefaultLight));

    /// <summary>Gets the appearance choice for the default colors in dark mode.</summary>
    public static string Settings_ThemeDefaultDark => _Get(nameof(Settings_ThemeDefaultDark));

    /// <summary>Gets the appearance choice for the Windows 11 colors in light mode.</summary>
    public static string Settings_ThemeWindows11Light => _Get(nameof(Settings_ThemeWindows11Light));

    /// <summary>Gets the appearance choice for the Windows 11 colors in dark mode.</summary>
    public static string Settings_ThemeWindows11Dark => _Get(nameof(Settings_ThemeWindows11Dark));

    /// <summary>Gets the toolbar button of the editing screen that goes back to the viewing screen, shown after an arrow icon.</summary>
    public static string Editing_Back => _Get(nameof(Editing_Back));

    /// <summary>Gets the undo button of the editing screen, shown after its icon.</summary>
    public static string Editing_UndoLabel => _Get(nameof(Editing_UndoLabel));

    /// <summary>Gets the redo button of the editing screen, shown after its icon.</summary>
    public static string Editing_RedoLabel => _Get(nameof(Editing_RedoLabel));

    /// <summary>Gets the place of the photo in the editing toolbar; {0} is its place from 1, {1} the number of photos.</summary>
    public static string Editing_PhotoCounter => _Get(nameof(Editing_PhotoCounter));

    /// <summary>Gets the title of the light group of the editing column, in capitals.</summary>
    public static string Editing_GroupLight => _Get(nameof(Editing_GroupLight));

    /// <summary>Gets the title of the color group of the editing column, in capitals.</summary>
    public static string Editing_GroupColor => _Get(nameof(Editing_GroupColor));

    /// <summary>Gets the title of the effects group of the editing column, in capitals.</summary>
    public static string Editing_GroupEffects => _Get(nameof(Editing_GroupEffects));

    /// <summary>Gets the last item of the folder tree, which adds a shared folder of a NAS.</summary>
    public static string Viewing_AddNetworkLocation => _Get(nameof(Viewing_AddNetworkLocation));

    /// <summary>Gets the menu item of a network location added by the user that takes it out of the tree.</summary>
    public static string Viewing_RemoveNetworkLocation => _Get(nameof(Viewing_RemoveNetworkLocation));

    /// <summary>Gets the short text shown in the tree on a network location that cannot be reached.</summary>
    public static string Viewing_NetworkUnreachable => _Get(nameof(Viewing_NetworkUnreachable));

    /// <summary>Gets the sentence shown instead of the grid when a network location cannot be opened.</summary>
    public static string Viewing_NetworkUnreachableHint => _Get(nameof(Viewing_NetworkUnreachableHint));

    /// <summary>Gets the context menu item that opens the Open with box.</summary>
    public static string Viewing_MenuOpenWith => _Get(nameof(Viewing_MenuOpenWith));

    /// <summary>Gets the context menu item that copies the image.</summary>
    public static string Viewing_MenuCopyImage => _Get(nameof(Viewing_MenuCopyImage));

    /// <summary>Gets the context menu item that shows the information panel.</summary>
    public static string Viewing_MenuInfo => _Get(nameof(Viewing_MenuInfo));

    /// <summary>Gets the message shown when the Open with box cannot be opened.</summary>
    public static string Viewing_OpenWithFailed => _Get(nameof(Viewing_OpenWithFailed));

    /// <summary>Gets the message shown after the image was copied.</summary>
    public static string Viewing_CopyImageDone => _Get(nameof(Viewing_CopyImageDone));

    /// <summary>Gets the message shown when the image cannot be copied.</summary>
    public static string Viewing_CopyImageFailed => _Get(nameof(Viewing_CopyImageFailed));

    /// <summary>Gets the title of the network locations section of the settings screen.</summary>
    public static string Settings_NetworkTitle => _Get(nameof(Settings_NetworkTitle));

    /// <summary>Gets the line under the network locations title that says what they are and who handles sign-in.</summary>
    public static string Settings_NetworkNote => _Get(nameof(Settings_NetworkNote));

    /// <summary>Gets the sentence shown while no network location is saved.</summary>
    public static string Settings_NetworkEmpty => _Get(nameof(Settings_NetworkEmpty));

    /// <summary>Gets the text of the button that adds a network location.</summary>
    public static string Settings_NetworkAdd => _Get(nameof(Settings_NetworkAdd));

    /// <summary>Gets the text of the button that removes a network location from the list.</summary>
    public static string Settings_NetworkRemove => _Get(nameof(Settings_NetworkRemove));

    /// <summary>Gets the example shown in the empty box where a network path is typed.</summary>
    public static string Settings_NetworkPrompt => _Get(nameof(Settings_NetworkPrompt));

    /// <summary>Gets the sentence shown when a typed network path is not of the form \\server\folder.</summary>
    public static string Settings_NetworkInvalid => _Get(nameof(Settings_NetworkInvalid));

    /// <summary>
    /// Reads one text for the current UI culture.
    /// </summary>
    /// <param name="key">The key of the text in <c>Strings.resx</c>.</param>
    /// <returns>The text, or <paramref name="key"/> itself when it is missing, so one missing text never breaks a screen.</returns>
    private static string _Get(string key) => _manager.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
