using System.Linq.Expressions;
using MoldeMVC_Core.Models;
using MongoDB.Driver;

namespace MoldeMVC_Core.Data
{
    public class AerolineaMongoContext
    {
        public IMongoCollection<Catalogo> Catalogos { get; }
        public IMongoCollection<Aeropuerto> Aeropuertos { get; }
        public IMongoCollection<Ruta> Rutas { get; }
        public IMongoCollection<Aeronave> Aeronaves { get; }
        public IMongoCollection<Vuelo> Vuelos { get; }
        public IMongoCollection<Pasajero> Pasajeros { get; }
        public IMongoCollection<Itinerario> Itinerarios { get; }
        public IMongoCollection<Reserva> Reservas { get; }
        public IMongoCollection<Asignacion> Asignaciones { get; }
        public IMongoCollection<Compra> Compras { get; }
        public IMongoCollection<DatosEmisor> DatosEmisor { get; }

        public AerolineaMongoContext(IMongoDatabase database)
        {
            Catalogos = database.GetCollection<Catalogo>("catalogos");
            Aeropuertos = database.GetCollection<Aeropuerto>("aeropuertos");
            Rutas = database.GetCollection<Ruta>("rutas");
            Aeronaves = database.GetCollection<Aeronave>("aeronaves");
            Vuelos = database.GetCollection<Vuelo>("vuelos");
            Pasajeros = database.GetCollection<Pasajero>("pasajeros");
            Itinerarios = database.GetCollection<Itinerario>("itinerarios");
            Reservas = database.GetCollection<Reserva>("reservas");
            Asignaciones = database.GetCollection<Asignacion>("asignaciones");
            Compras = database.GetCollection<Compra>("compras");
            DatosEmisor = database.GetCollection<DatosEmisor>("datosEmisor");
        }

        public async Task<List<string>> ObtenerEstadosOcupanInventarioAsync()
        {
            var estados = await Catalogos
                .Find(c => c.tipo == "EstadoAsignacion" && c.ocupaInventario == true)
                .Project(c => c.codigo)
                .ToListAsync();

            return estados.Count > 0 ? estados : new List<string> { "PENDIENTE", "CONFIRMADA" };
        }

        public async Task<List<Asignacion>> ObtenerAsignacionesQueOcupanAsync(FilterDefinition<Asignacion> filtro)
        {
            var estadosQueOcupan = await ObtenerEstadosOcupanInventarioAsync();
            var filtroOcupan = Builders<Asignacion>.Filter.In(a => a.estado, estadosQueOcupan);

            return await Asignaciones
                .Find(Builders<Asignacion>.Filter.And(filtro, filtroOcupan))
                .ToListAsync();
        }

        public async Task<int> ExpirarReservasVencidasAsync()
        {
            var ahora = DateTime.UtcNow;
            var filtroVencidas = Builders<Reserva>.Filter.Eq(r => r.estado, "PENDIENTE")
                               & Builders<Reserva>.Filter.Ne(r => r.fechaExpiracion, null)
                               & Builders<Reserva>.Filter.Lt(r => r.fechaExpiracion, ahora);

            var vencidas = await Reservas.Find(filtroVencidas).ToListAsync();
            if (vencidas.Count == 0)
            {
                return 0;
            }

            var ids = vencidas.Select(r => r._id).ToList();

            await Reservas.UpdateManyAsync(
                Builders<Reserva>.Filter.In(r => r._id, ids),
                Builders<Reserva>.Update.Set(r => r.estado, "EXPIRADA"));

            await Asignaciones.UpdateManyAsync(
                Builders<Asignacion>.Filter.In(a => a.reservaId, ids) &
                Builders<Asignacion>.Filter.Eq(a => a.estado, "PENDIENTE"),
                Builders<Asignacion>.Update.Set(a => a.estado, "LIBERADA"));

            return vencidas.Count;
        }

        public async Task<int> ObtenerSiguienteIdSqlAsync<T>(IMongoCollection<T> coleccion, Expression<Func<T, int>> selector)
        {
            FieldDefinition<T> campo = new ExpressionFieldDefinition<T, int>(selector);
            var orden = Builders<T>.Sort.Descending(campo);
            var ultimo = await coleccion
                .Find(Builders<T>.Filter.Empty)
                .Sort(orden)
                .Limit(1)
                .FirstOrDefaultAsync();

            if (ultimo == null)
            {
                return 1;
            }

            var compilado = selector.Compile();
            return compilado(ultimo) + 1;
        }
    }
}
