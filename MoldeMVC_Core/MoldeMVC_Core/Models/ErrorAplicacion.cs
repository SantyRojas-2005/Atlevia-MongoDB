namespace MoldeMVC_Core.Models
{
    public class ErrorAplicacion
    {
        public string? RequestId { get; set; }
        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
