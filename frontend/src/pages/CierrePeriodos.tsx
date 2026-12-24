import { useCallback, useEffect, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { Enlace } from "../components/Enlace";
import { api } from "../lib/cliente";
import { fecha, fechaHora } from "../lib/format";
import { finDeMes, hoyIso, masDias } from "../lib/hoy";
import { useToast } from "../lib/toast";

/** GET /parametros/bloqueos: hasta qué día está cerrado cada documento. */
interface Cierre { tipo: string; nombre: string; fecha: string | null; cambiadoPor: string | null; cambiadoEn: string | null }
/** GET /parametros/bloqueos/pendiente?hasta= */
interface Pendiente { que: string; cuantos: number; ruta: string }

/** El último día del trimestre anterior al de una fecha. */
export const finDelTrimestrePasado = (iso: string): string => finDeMes(iso, -((Number(iso.slice(5, 7)) - 1) % 3) - 1);

/** Hasta cuándo está cerrado cada documento: lo ya declarado o entregado a la asesoría no se hace, no se cambia ni se anula. */
export function CierrePeriodos() {
  const toast = useToast();
  const [cierres, setCierres] = useState<Cierre[] | null>(null);
  const [puestas, setPuestas] = useState<Record<string, string>>({});
  const [hasta, setHasta] = useState(() => finDeMes(hoyIso(), -1));
  const [pendientes, setPendientes] = useState<Pendiente[] | null>(null);
  const [error, setError] = useState("");
  const [abriendo, setAbriendo] = useState(false);
  const [guardando, setGuardando] = useState(false);

  const cargar = useCallback(() => {
    api.get<Cierre[]>("/parametros/bloqueos").then((l) => {
      setCierres(l);
      setPuestas(Object.fromEntries(l.map((c) => [c.tipo, c.fecha ?? ""])));
      setError("");
    }).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    if (!hasta) return;
    let vigente = true;
    api.get<Pendiente[]>(`/parametros/bloqueos/pendiente?hasta=${hasta}`).then((l) => vigente && setPendientes(Array.isArray(l) ? l : [])).catch(() => vigente && setPendientes(null));
    return () => { vigente = false; };
  }, [hasta]);

  const cambian = (cierres ?? []).filter((c) => (puestas[c.tipo] ?? "") !== (c.fecha ?? ""));
  // Quitar la fecha o ponerla antes deja otra vez a mano lo que ya estaba cerrado.
  const seAbren = cambian.filter((c) => c.fecha && (puestas[c.tipo] || "") < c.fecha);
  async function guardar() {
    setAbriendo(false);
    setGuardando(true);
    await api.put("/parametros/bloqueos", cambian.map((c) => ({ tipo: c.tipo, fecha: puestas[c.tipo] || null })))
      .then(() => { toast("Guardado.", "ok"); cargar(); })
      .catch((e: Error) => toast(e.message, "err"));
    setGuardando(false);
  }

  const atajos = [{ nombre: "Mes pasado", dia: finDeMes(hoyIso(), -1) }, { nombre: "Trimestre pasado", dia: finDelTrimestrePasado(hoyIso()) }];
  return (
    <div>
      <div className="cabecera-lista">
        <h1>Cierre de periodos</h1>
        <div className="acciones-lista">
          <button type="button" className="btn" disabled={cambian.length === 0 || guardando} onClick={() => (seAbren.length > 0 ? setAbriendo(true) : void guardar())}>Guardar</button>
        </div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!cierres && !error && <p className="muted">Cargando…</p>}
      {cierres && (
        <>
          <div className="acciones-lista filtros-lista">
            <label className="entre-fechas">Cerrar hasta <input type="date" value={hasta} max={hoyIso()} onChange={(e) => setHasta(e.target.value)} /></label>
            <div className="segmentado" role="group" aria-label="Periodo">
              {atajos.map((a) => <button key={a.nombre} type="button" className={hasta === a.dia ? "activo" : ""} aria-pressed={hasta === a.dia} onClick={() => setHasta(a.dia)}>{a.nombre}</button>)}
            </div>
            <button type="button" className="btn small secondary" disabled={!hasta} onClick={() => setPuestas(Object.fromEntries(cierres.map((c) => [c.tipo, hasta])))}>Aplicar a todos</button>
          </div>
          {hasta && pendientes && (
            <section className="tarjeta-lista tarjeta-seccion" aria-label="Pendientes">
              <div className="cabecera-tarjeta"><h2>Pendientes hasta el {fecha(hasta)}</h2></div>
              {pendientes.length === 0 ? <p className="vacio-ficha">Sin documentos pendientes.</p> : (
                <table className="tabla-ficha" aria-label="Documentos pendientes">
                  <thead><tr><th>Pendiente</th><th className="num">Número</th><th aria-label="Ver" /></tr></thead>
                  <tbody>
                    {pendientes.map((p) => (
                      <tr key={p.que}><td data-titulo="Pendiente">{p.que}</td><td data-titulo="Número" className="num">{p.cuantos}</td><td><Enlace a={p.ruta}>Ver</Enlace></td></tr>
                    ))}
                  </tbody>
                </table>
              )}
            </section>
          )}
          <section className="tarjeta-lista tarjeta-seccion" aria-label="Documentos">
            <table className="tabla-ficha" aria-label="Cierre por documento">
              <thead><tr><th>Documentos</th><th>Cerrado hasta</th><th>Último cambio</th></tr></thead>
              <tbody>
                {cierres.map((c) => (
                  <tr key={c.tipo}>
                    <td data-titulo="Documentos">{c.nombre}</td>
                    <td data-titulo="Cerrado hasta">
                      <span className="fecha-con-boton">
                        <input type="date" value={puestas[c.tipo] ?? ""} max={hoyIso()} aria-label={`${c.nombre}: cerrado hasta`} onChange={(e) => setPuestas({ ...puestas, [c.tipo]: e.target.value })} />
                        {puestas[c.tipo] && <button type="button" className="btn small terciario" aria-label={`Reabrir ${c.nombre}`} onClick={() => setPuestas({ ...puestas, [c.tipo]: "" })}>Reabrir</button>}
                      </span>
                    </td>
                    <td data-titulo="Último cambio">{c.cambiadoEn ? `${c.fecha ? "Cerrado" : "Abierto"}${c.cambiadoPor ? ` por ${c.cambiadoPor}` : ""} el ${fechaHora(c.cambiadoEn)}` : ""}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </section>
        </>
      )}
      {abriendo && (
        <Confirmacion titulo="Reabrir periodo" textoAceptar="Reabrir" onAceptar={guardar} onCancelar={() => setAbriendo(false)}>
          Se podrán emitir, modificar y anular documentos de fechas ya cerradas.{" "}
          {seAbren.map((c) => `${c.nombre}: ${puestas[c.tipo] ? `desde el ${fecha(masDias(puestas[c.tipo], 1))}` : "todas las fechas"}.`).join(" ")}
        </Confirmacion>
      )}
    </div>
  );
}
