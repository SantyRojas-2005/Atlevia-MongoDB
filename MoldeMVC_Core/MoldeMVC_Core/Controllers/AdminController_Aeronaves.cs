using Microsoft.AspNetCore.Mvc;

namespace MoldeMVC_Core.Controllers
{
    public partial class AdminController
    {
        // Redirige al controlador CRUD estándar AeronavesController
        [HttpGet]
        public Task<IActionResult> Aeronaves()
        {
            return Task.FromResult<IActionResult>(RedirectToAction("Index", "Aeronaves"));
        }
    }
}
