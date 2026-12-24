import { useEffect, useMemo, useState } from "react";
import { DataTable, type Columna } from "../components/DataTable";
import { Enlace } from "../components/Enlace";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { cantidad, eur, tantoPorCiento } from "../lib/format";
import { anioActual } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { AGRUPACIONES, type AgrupacionReclamaciones, type GrupoReclamaciones, type ResumenDeReclamaciones } from "../lib/reclamacionesVenta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

const FICHAS: Partial<Record<AgrupacionReclamaciones, string>> = { Cliente: "/clientes", Articulo: "/productos" };
const parte = (n: number, total: number) => (total ? tantoPorCiento(Math.round((n * 100) / total)) : "");

/** De qué se quejan los clientes: cuántas reclamaciones, cuánto piden, cuánto se les reconoce y cuánto se tarda en contestarles. */
export function ResumenReclamaciones() {
  const toast = useToast();
  const [por, setPor] = useState<AgrupacionReclamaciones>("Motivo");
  const [desde, setDesde] = useState(`${anioActual()}-01-01`);
  const [hasta, setHasta] = useState("");
  const [resumen, setResumen] = useState<ResumenDeReclamaciones | null>(null);
  const [error, setError] = useState("");
  const consulta = consultaDe({ por, desde, hasta });
  useEffect(() => {
    let vigente = true;
    api.get<ResumenDeReclamaciones>(`/reclamaciones-venta/resumen${consulta}`).then((r) => { if (vigente) { setResumen(r); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [consulta]);
  const descargar = (formato: "pdf" | "csv") => descargarListado(`/reclamaciones-venta/resumen.${formato}${consulta}`, `resumen-reclamaciones.${formato}`).catch((e: Error) => toast(e.message, "err"));

  const total = resumen?.total;
  const columnas = useMemo<Columna<GrupoReclamaciones>[]>(() => [
    { clave: "nombre", titulo: AGRUPACIONES.find((a) => a.valor === por)?.nombre ?? "", minimo: 200, valor: (g) => g.nombre, render: (g) => (FICHAS[por] && g.id ? <Enlace a={`${FICHAS[por]}/${g.id}`}>{g.nombre}</Enlace> : <strong>{g.nombre}</strong>) },
    { clave: "total", titulo: "Reclamaciones", numerica: true, valor: (g) => g.total, render: (g) => cantidad(g.total) },
    { clave: "parte", titulo: "Del total", numerica: true, valor: (g) => (total?.total ? g.total / total.total : 0), render: (g) => parte(g.total, total?.total ?? 0) },
    { clave: "sin", titulo: "Sin contestar", numerica: true, valor: (g) => g.sinContestar, render: (g) => (g.sinContestar ? cantidad(g.sinContestar) : "") },
    { clave: "si", titulo: "Aceptadas", numerica: true, valor: (g) => g.aceptadas, render: (g) => (g.aceptadas ? cantidad(g.aceptadas) : "") },
    { clave: "no", titulo: "No aceptadas", numerica: true, valor: (g) => g.rechazadas, render: (g) => (g.rechazadas ? cantidad(g.rechazadas) : "") },
    { clave: "dias", titulo: "Días de respuesta", numerica: true, valor: (g) => g.diasMedios ?? 0, render: (g) => (g.diasMedios === null ? "" : cantidad(g.diasMedios)) },
    { clave: "reclamado", titulo: "Reclaman", numerica: true, valor: (g) => g.reclamado, render: (g) => (g.reclamado ? eur(g.reclamado) : "") },
    { clave: "reconocido", titulo: "Importe reconocido", numerica: true, valor: (g) => g.reconocido, render: (g) => (g.reconocido ? eur(g.reconocido) : "") },
  ], [por, total]);

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Resumen de reclamaciones</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" onClick={() => void descargar("pdf")}>Imprimir</button>
        </div>
      </div>
      <div className="acciones-lista filtros-lista">
        <label className="entre-fechas">Por <select value={por} onChange={(e) => setPor(e.target.value as AgrupacionReclamaciones)}>{AGRUPACIONES.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}</select></label>
        <label className="entre-fechas">Desde <input type="date" value={desde} onChange={(e) => setDesde(e.target.value)} /></label>
        <label className="entre-fechas">Hasta <input type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></label>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!resumen && !error && <p className="muted">Cargando…</p>}
      {resumen && total && total.total > 0 && (
        <dl className="datos-lote resumen-reclamaciones">
          <div><dt>Reclamaciones</dt><dd>{cantidad(total.total)}</dd></div>
          <div><dt>Sin contestar</dt><dd>{cantidad(total.sinContestar)}</dd></div>
          <div><dt>Aceptadas</dt><dd>{cantidad(total.aceptadas)} de {cantidad(total.aceptadas + total.rechazadas)} contestadas</dd></div>
          <div><dt>Plazo medio de respuesta</dt><dd>{total.diasMedios === null ? "Sin reclamaciones contestadas" : `${cantidad(total.diasMedios)} ${total.diasMedios === 1 ? "día" : "días"} de media`}</dd></div>
          <div><dt>Reclaman</dt><dd>{eur(total.reclamado)}</dd></div>
          <div><dt>Importe reconocido</dt><dd>{eur(total.reconocido)}</dd></div>
        </dl>
      )}
      {resumen && (
        <div className="tarjeta-lista">
          <DataTable key={por} nombres={["grupo", "grupos"]} exportarComo="resumen-reclamaciones" columnas={columnas} filas={resumen.grupos} claveFila={(g) => g.id ?? g.nombre} vacio="No hay reclamaciones entre esos días." />
        </div>
      )}
      {por === "Articulo" && resumen && resumen.grupos.length > 0 && <p className="nota-corregida">Una reclamación con varios artículos se cuenta en cada uno.</p>}
    </div>
  );
}
