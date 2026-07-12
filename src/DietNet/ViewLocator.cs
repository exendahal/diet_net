using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using DietNet.ViewModels;

namespace DietNet;

/// <summary>
/// Resolves a View for a given ViewModel by naming convention
/// (…ViewModels.FooViewModel → …Views.Foo). Wired up in App.axaml.
/// </summary>
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null)
            return null;

        var name = param.GetType().FullName!
            .Replace("ViewModels", "Views", StringComparison.Ordinal)
            .Replace("ViewModel", string.Empty, StringComparison.Ordinal);
        var type = Type.GetType(name);

        if (type != null)
            return (Control)Activator.CreateInstance(type)!;

        return new TextBlock { Text = "Not Found: " + name };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
