// ==========================================================================
//  SCRIPT 3 - VUELOS PROXIMOS DE AerolineaVIP_MongoBD (solo agrega, no borra)
//
//  QUE HACE: crea los vuelos (y su itinerario diario) que falten desde HOY
//  hasta HOY + DIAS_ADELANTE dias, usando las frecuencias activas de cada
//  ruta. Sirve para tener vuelos reservables en los dias siguientes y poder
//  probar busqueda, reservas, check-in, counter y comprobantes.
//
//  COMO EJECUTARLO (la base ya debe estar creada con los scripts 1 y 2):
//    mongosh --file 03_Vuelos_Proximos_AerolineaVIP_Mongo.js
//
//  NOTAS
//  - NO vacia ninguna coleccion: no toca vuelos, reservas ni compras existentes.
//  - Se puede ejecutar todas las veces que haga falta: un vuelo se crea solo si
//    no existe ya la misma frecuencia en la misma fecha, y un itinerario solo si
//    no existe su referencia IT-FUT-aaaammdd. Si no falta nada, no inserta nada.
//  - Los vuelos nuevos quedan PROGRAMADO, con la misma asignacion de aeronaves
//    del script 2: AV-03 los domingos, AV-02 en rutas con Guayaquil y AV-01 en el resto.
//  - El idSql de cada documento nuevo continua desde el mayor existente.
//  - Las fechas se guardan a las 00:00 UTC del dia de operacion (igual que el script 2).
//  - La aplicacion ASP.NET NO crea ni migra bases de datos ni vuelos al iniciar: este script
//    es la forma de agregar vuelos nuevos cuando se necesiten.
// ==========================================================================

use("AerolineaVIP_MongoBD");

const DIAS_ADELANTE = 30;   // cambia este numero para generar mas o menos dias

const oid = (col, n) => ObjectId("6a00" + col + n.toString(16).padStart(18, "0"));
const DIA_CORTO = ["Dom", "Lun", "Mar", "Mie", "Jue", "Vie", "Sab"];

print("Agregando vuelos proximos en AerolineaVIP_MongoBD (hoy + " + DIAS_ADELANTE + " dias)...");

// Fecha de hoy (calendario local de quien ejecuta el script) llevada a 00:00 UTC
const ahora = new Date();
const baseUtc = Date.UTC(ahora.getFullYear(), ahora.getMonth(), ahora.getDate());
const desde = new Date(baseUtc);
const hasta = new Date(baseUtc + (DIAS_ADELANTE + 1) * 86400000);

const claveDia = d => d.toISOString().slice(0, 10);   // aaaa-mm-dd

const rutas = db.rutas.find({ activa: true }).sort({ idSql: 1 }).toArray();
const aeronaves = db.aeronaves.find({ estado: "DISPONIBLE" }).toArray();
const aeroPorMatricula = {};
aeronaves.forEach(a => { aeroPorMatricula[a.matricula] = a; });

if (rutas.length === 0) {
  print("  No hay rutas activas: ejecuta primero el script 2. No se agrego nada.");
} else {
  // ---------------- Vuelos ----------------
  const vuelosEnRango = db.vuelos.find({ fechaOperacion: { $gte: desde, $lt: hasta } }).toArray();
  const yaExiste = new Set(vuelosEnRango.map(v => v.frecuencia.idSql + "|" + claveDia(v.fechaOperacion)));

  const ultimoVuelo = db.vuelos.find({}, { idSql: 1 }).sort({ idSql: -1 }).limit(1).toArray();
  let siguienteVuelo = (ultimoVuelo.length > 0 ? ultimoVuelo[0].idSql : 1000) + 1;

  const vuelosNuevos = [];
  for (let offset = 0; offset <= DIAS_ADELANTE; offset++) {
    const fechaOp = new Date(baseUtc + offset * 86400000);
    const jsDay = fechaOp.getUTCDay();               // 0 = Dom ... 6 = Sab
    const diaSemana = jsDay === 0 ? 7 : jsDay;       // 1 = Lun ... 7 = Dom

    rutas.forEach(r => {
      (r.frecuencias || []).forEach(f => {
        if (!f.activa || f.diaSemana !== diaSemana) return;
        const clave = f.idSql + "|" + claveDia(fechaOp);
        if (yaExiste.has(clave)) return;

        let matricula = "AV-01";
        if (diaSemana === 7) matricula = "AV-03";
        else if (r.origen.codigoIATA === "GYE" || r.destino.codigoIATA === "GYE") matricula = "AV-02";
        const nave = aeroPorMatricula[matricula] || aeronaves[0];

        vuelosNuevos.push({
          _id: oid("05", siguienteVuelo),
          idSql: siguienteVuelo,
          fechaOperacion: fechaOp,
          estado: "PROGRAMADO",
          ruta: {
            rutaId: r._id,
            tarifaReferencial: r.tarifaReferencial,
            origen: r.origen,
            destino: r.destino
          },
          frecuencia: {
            idSql: f.idSql,
            diaSemana: f.diaSemana,
            horaSalida: f.horaSalida,
            horaLlegada: f.horaLlegada
          },
          aeronave: nave ? {
            aeronaveId: nave._id,
            matricula: nave.matricula,
            modelo: nave.modelo.nombre,
            fabricante: nave.modelo.fabricante,
            capacidadAsientos: nave.modelo.capacidadAsientos
          } : null
        });
        yaExiste.add(clave);
        siguienteVuelo++;
      });
    });
  }

  if (vuelosNuevos.length > 0) db.vuelos.insertMany(vuelosNuevos);

  // ---------------- Itinerarios diarios ----------------
  const itinerarios = db.itinerarios.find({}).toArray();
  const referencias = new Set(itinerarios.map(i => i.referencia));
  let siguienteItin = itinerarios.reduce((m, i) => Math.max(m, i.idSql), 100) + 1;
  let siguienteTramo = itinerarios.reduce((m, i) => (i.tramos || []).reduce((mm, t) => Math.max(mm, t.idSql), m), 0) + 1;

  const todosLosVuelos = vuelosEnRango.concat(vuelosNuevos);
  const itinerariosNuevos = [];
  for (let offset = 0; offset <= DIAS_ADELANTE; offset++) {
    const fechaOp = new Date(baseUtc + offset * 86400000);
    const yyyy = fechaOp.getUTCFullYear();
    const mm = String(fechaOp.getUTCMonth() + 1).padStart(2, "0");
    const dd = String(fechaOp.getUTCDate()).padStart(2, "0");
    const referencia = "IT-FUT-" + yyyy + mm + dd;
    if (referencias.has(referencia)) continue;

    const dia = claveDia(fechaOp);
    const delDia = todosLosVuelos
      .filter(v => claveDia(v.fechaOperacion) === dia && v.estado !== "CANCELADO")
      .sort((a, b) => a.frecuencia.horaSalida.localeCompare(b.frecuencia.horaSalida));
    if (delDia.length < 2) continue;

    const esDomingo = fechaOp.getUTCDay() === 0;
    const tramos = delDia.slice(0, esDomingo ? 4 : 2);
    if (tramos.length < 2) continue;

    let nombre;
    if (esDomingo && tramos.length === 4) {
      nombre = "Quito – Galápagos – Quito (escala en Guayaquil) · " + dd + "/" + mm + "/" + yyyy;
    } else {
      const origen = tramos[0].ruta.origen.localidad;
      const destino = tramos[0].ruta.destino.localidad;
      nombre = origen + " – " + destino + " – " + origen + " · " + dd + "/" + mm + "/" + yyyy;
    }

    itinerariosNuevos.push({
      _id: oid("07", siguienteItin),
      idSql: siguienteItin,
      referencia: referencia,
      nombre: nombre,
      estado: "ACTIVO",
      tramos: tramos.map((v, idx) => ({ idSql: siguienteTramo++, orden: idx + 1, vueloId: v._id }))
    });
    referencias.add(referencia);
    siguienteItin++;
  }

  if (itinerariosNuevos.length > 0) db.itinerarios.insertMany(itinerariosNuevos);

  print("  vuelos nuevos: +" + vuelosNuevos.length + " (total: " + db.vuelos.countDocuments() + ")");
  print("  itinerarios nuevos: +" + itinerariosNuevos.length + " (total: " + db.itinerarios.countDocuments() + ")");
  if (vuelosNuevos.length === 0 && itinerariosNuevos.length === 0) {
    print("  Ya estaba todo al dia: no faltaba ningun vuelo ni itinerario en ese rango.");
  }

  // ---------------- Resumen de los proximos 7 dias ----------------
  print("");
  print("Vuelos programados en los proximos 7 dias:");
  const resumenHasta = new Date(baseUtc + 8 * 86400000);
  const proximos = db.vuelos.find({ fechaOperacion: { $gte: desde, $lt: resumenHasta } }).toArray();
  for (let offset = 0; offset <= 7; offset++) {
    const fechaOp = new Date(baseUtc + offset * 86400000);
    const dia = claveDia(fechaOp);
    const delDia = proximos.filter(v => claveDia(v.fechaOperacion) === dia);
    const programados = delDia.filter(v => v.estado === "PROGRAMADO").length;
    print("  " + dia + " (" + DIA_CORTO[fechaOp.getUTCDay()] + "): " + delDia.length + " vuelos (" + programados + " PROGRAMADO)");
  }
}

print("Listo.");
