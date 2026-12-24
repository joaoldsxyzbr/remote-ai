using RemoteAi.Core;

namespace RemoteAi.Windows;

internal sealed class WindowsApprovalService : IApprovalService
{
    private readonly Control _invoker;

    public WindowsApprovalService(Control invoker)
    {
        _invoker = invoker;
    }

    public async Task<bool> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ApprovalForm? form = null;
        using var registration = cancellationToken.Register(() =>
        {
            completion.TrySetCanceled(cancellationToken);
            try
            {
                if (form is not null && _invoker.IsHandleCreated)
                {
                    _invoker.BeginInvoke(() => form.DialogResult = DialogResult.Cancel);
                }
            }
            catch (Exception)
            {
            }
        });

        try
        {
            _invoker.BeginInvoke(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                    return;
                }

                form = new ApprovalForm(request);
                using (form)
                {
                    var result = form.ShowDialog();
                    completion.TrySetResult(result == DialogResult.OK);
                }
            });
        }
        catch (Exception)
        {
            return false;
        }

        return await completion.Task;
    }
}
