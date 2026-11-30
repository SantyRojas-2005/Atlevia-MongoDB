namespace MoldeMVC_Core.Models
{
    public partial class UsuarioSistema
    {
        public string? Id { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? PhoneNumber { get; set; }
        public string RolPrincipal { get; set; } = "Cliente";
        public bool Bloqueado { get; set; }
    }

    public partial class RolSistema
    {
        public string Id { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public bool EsRolSistema { get; set; }
        public int UsuariosAsignados { get; set; }
        public List<string> Permisos { get; set; } = new();
    }
}
