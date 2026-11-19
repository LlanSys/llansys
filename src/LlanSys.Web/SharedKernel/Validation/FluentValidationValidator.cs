using FluentValidation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace LlanSys.Web.SharedKernel.Validation;

/// <summary>
/// Bridges FluentValidation into an <see cref="EditForm"/> for UI feedback.
/// Handlers still validate on the server before any mutation.
/// </summary>
public sealed class FluentValidationValidator : ComponentBase, IDisposable
{
    private ValidationMessageStore? messages;
    private EditContext? subscribedContext;

    [CascadingParameter]
    private EditContext? CurrentEditContext
    {
        get; set;
    }

    [Inject] private IServiceProvider Services { get; set; } = default!;

    protected override void OnParametersSet()
    {
        if (CurrentEditContext is null)
        {
            throw new InvalidOperationException($"{nameof(FluentValidationValidator)} must be placed inside an EditForm.");
        }

        if (ReferenceEquals(subscribedContext, CurrentEditContext))
        {
            return;
        }

        Unsubscribe();
        subscribedContext = CurrentEditContext;
        messages = new ValidationMessageStore(CurrentEditContext);
        CurrentEditContext.OnValidationRequested += OnValidationRequested;
        CurrentEditContext.OnFieldChanged += OnFieldChanged;
    }

    private void OnValidationRequested(object? sender, ValidationRequestedEventArgs e)
    {
        Validate(null);
    }

    private void OnFieldChanged(object? sender, FieldChangedEventArgs e)
    {
        Validate(e.FieldIdentifier);
    }

    private void Validate(FieldIdentifier? field)
    {
        var context = subscribedContext!;
        var validatorType = typeof(IValidator<>).MakeGenericType(context.Model.GetType());
        if (Services.GetService(validatorType) is not IValidator validator)
        {
            return;
        }

        var result = validator.Validate(new ValidationContext<object>(context.Model));

        if (field is { } single)
        {
            messages!.Clear(single);
            foreach (var failure in result.Errors.Where(f => f.PropertyName == single.FieldName))
            {
                messages.Add(single, failure.ErrorMessage);
            }
        }
        else
        {
            messages!.Clear();
            foreach (var failure in result.Errors)
            {
                messages.Add(context.Field(failure.PropertyName), failure.ErrorMessage);
            }
        }

        context.NotifyValidationStateChanged();
    }

    private void Unsubscribe()
    {
        if (subscribedContext is not null)
        {
            subscribedContext.OnValidationRequested -= OnValidationRequested;
            subscribedContext.OnFieldChanged -= OnFieldChanged;
        }
    }

    public void Dispose()
    {
        Unsubscribe();
    }
}
