using Ironmon.Tracker.Protocol.Wardrobe;
using Microsoft.AspNetCore.Components.Web;

namespace Ironmon.Tracker.App.Components.Wardrobe;

/// <summary>
/// Manages the explicit named-outfit operations within the shared wardrobe.
/// </summary>
public partial class WardrobeDialog
{
    private const string MissingPieceKey = "Prism.PieceMissing";
    private const string LockedPieceKey = "Prism.PieceLocked";
    private const string RenameTitleKey = "Prism.Wardrobe.RenameLook";
    private const string _pieceSeparator = " · ";

    /// <summary>
    /// Checks for pieces that no longer appear in the installed catalog.
    /// </summary>
    /// <param name="profile">The saved outfit.</param>
    /// <returns>Whether a piece is absent or unavailable locally.</returns>
    private bool IsMissingPiece(WardrobeOutfitProfilePayload profile)
        => AppearanceKeys(profile.Appearance).Any(key => !Client.Catalog.Any(item => item.Key == key && item.Available));

    /// <summary>
    /// Gets the heading for the current saved-look action.
    /// </summary>
    private string ProfileFormTitle => _form switch
    {
        ProfileForm.New => WardrobeUi.SaveCurrent,
        ProfileForm.Rename => RenameTitleKey,
        ProfileForm.Replace => WardrobeUi.ReplaceQuestion,
        _ => WardrobeUi.DeleteQuestion
    };

    /// <summary>
    /// Gets the commit action for the captured saved look.
    /// </summary>
    private string ProfileFormAction => _form switch
    {
        ProfileForm.New => WardrobeUi.SaveProfile,
        ProfileForm.Rename => WardrobeUi.SaveName,
        ProfileForm.Replace => WardrobeUi.ReplaceProfile,
        _ => WardrobeUi.DeleteProfile
    };

    /// <summary>
    /// Gets the saved outfit currently shown by the confirmation or naming form.
    /// </summary>
    private WardrobeOutfitProfilePayload? FormProfile => _state.OutfitProfiles.FirstOrDefault(profile => profile.Id == _formProfileId);

    /// <summary>
    /// Submits a saved-outfit name with the standard Enter key.
    /// </summary>
    /// <param name="args">The naming input's keyboard event.</param>
    /// <returns>Completion after any requested profile operation.</returns>
    private Task ProfileNameKeyDown(KeyboardEventArgs args)
        => args.Key == TrackerKeyboardKeys.Enter ? CommitProfileAsync() : Task.CompletedTask;

    /// <summary>
    /// Formats a saved-profile option, marking a modified loaded appearance without explanatory copy.
    /// </summary>
    /// <param name="profile">The named saved outfit.</param>
    /// <returns>The saved name with a small edited marker when applicable.</returns>
    private string ProfileOption(WardrobeOutfitProfilePayload profile)
        => profile.Name + (profile.Id == _state.LoadedProfileId && (profile.Appearance with { SkinTone = Appearance.SkinTone }) != Appearance ? _editedSuffix : string.Empty);

    /// <summary>
    /// Describes the actual outfit and hairstyle saved in one profile.
    /// </summary>
    /// <param name="profile">The named saved outfit.</param>
    /// <returns>The saved outfit, hair and accessory names or an unavailable-item state.</returns>
    private string ProfilePieces(WardrobeOutfitProfilePayload profile)
    {
        if (!profile.Available)
        {
            if (IsMissingPiece(profile))
                return Text[MissingPieceKey];

            foreach (string key in AppearanceKeys(profile.Appearance))
            {
                if (!_owned.Contains(key))
                    return Text[LockedPieceKey, Client.Catalog.First(item => item.Key == key).Name];
            }

            return Text[WardrobeUi.Unavailable];
        }

        string hair = HairStyle(profile.Appearance);
        List<string> names = [ItemName(WardrobeProtocol.Clothes, profile.Appearance.Clothes), ItemName(WardrobeProtocol.Hair, hair)];
        if (profile.Appearance.Hat is { Length: > 0 } hat)
            names.Add(ItemName(WardrobeProtocol.Hat, hat));

        if (profile.Appearance.Hat2 is { Length: > 0 } hat2)
            names.Add(ItemName(WardrobeProtocol.Hat, hat2));

        return string.Join(_pieceSeparator, names);
    }

    /// <summary>
    /// Loads a saved outfit while leaving the equipped character and skin tone unchanged.
    /// </summary>
    /// <param name="profile">The available saved outfit.</param>
    /// <returns>Completion after the native profile validation and draft update.</returns>
    private Task LoadProfileAsync(WardrobeOutfitProfilePayload profile)
        => profile.Available ? MutateAsync(WardrobeAction.LoadProfile, profileId: profile.Id) : Task.CompletedTask;

    /// <summary>
    /// Opens a local saved-outfit form with the current native appearance still visible.
    /// </summary>
    /// <param name="form">The explicit profile operation.</param>
    /// <param name="profile">The existing named outfit when required.</param>
    private void OpenProfileForm(ProfileForm form, WardrobeOutfitProfilePayload? profile = null)
    {
        _category = WardrobeUi.ProfilesCategory;
        _form = form;
        _formProfileId = profile?.Id;
        _formName = form == ProfileForm.Rename ? profile?.Name ?? string.Empty : string.Empty;
        _formError = null;
        _error = null;
        _confirmation = Confirmation.None;
    }

    /// <summary>
    /// Dismisses a saved-outfit form without a game mutation.
    /// </summary>
    private void CloseProfileForm()
    {
        _form = ProfileForm.None;
        _formError = null;
    }

    /// <summary>
    /// Validates a requested name and submits the explicit saved-outfit operation.
    /// </summary>
    /// <returns>Completion after the profile is saved, renamed, replaced or deleted.</returns>
    private Task CommitProfileAsync()
    {
        string name = _formName.Trim();
        if (_form is ProfileForm.New or ProfileForm.Rename)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 48 || name.Any(char.IsControl))
            {
                _formError = Text[WardrobeUi.InvalidName];
                return Task.CompletedTask;
            }

            if (_state.OutfitProfiles.Any(profile => profile.Id != _formProfileId && string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                _formError = Text[WardrobeUi.DuplicateName];
                return Task.CompletedTask;
            }
        }

        return _form switch
        {
            ProfileForm.New => MutateAsync(WardrobeAction.SaveProfile, profileId: Guid.NewGuid().ToString(Ironmon.Tracker.Protocol.Transport.TrackerProtocol.RequestIdFormat), name: name),
            ProfileForm.Rename => MutateAsync(WardrobeAction.RenameProfile, profileId: _formProfileId, name: name),
            ProfileForm.Replace when FormProfile is { } profile => MutateAsync(WardrobeAction.ReplaceProfile, profileId: profile.Id, name: profile.Name),
            ProfileForm.Delete => MutateAsync(WardrobeAction.DeleteProfile, profileId: _formProfileId),
            _ => Task.CompletedTask
        };
    }
}
