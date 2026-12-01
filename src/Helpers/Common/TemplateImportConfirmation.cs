using System.Threading.Tasks;
using GeoChemistryNexus.Services;

namespace GeoChemistryNexus.Helpers;

internal sealed class TemplateImportConfirmation(int fileCount)
{
    private bool? _batchDecision;

    public async Task<bool> ConfirmReplacementAsync(string message)
    {
        if (_batchDecision is bool replace)
            return replace;

        var language = LanguageService.Instance;
        var result = await NotificationManager.Instance.ShowDialogAsync(
            language["Confirm"],
            message,
            language["overwrite"],
            language["template_import_skip"],
            fileCount > 2 ? language["template_import_apply_to_remaining_conflicts"] : null);

        if (result.OptionChecked)
            _batchDecision = result.Confirmed;

        return result.Confirmed;
    }
}
