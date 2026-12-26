import { useEffect, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { AbrirCaja } from "../components/DialogosCaja";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { SelectorSerie } from "../components/SelectorSerie";
import { leerAlmacenes } from "../lib/almacenes";
import { textoDiferencia, type Caja, type ResumenTurno } from "../lib/cajas";
import { textoCentro, useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { eur, fechaHora } from "../lib/format";
import type { OpcionesMostrador } from "../lib/mostrador";
import type { Almacen } from "../lib/movimientosStock";
import { useSeriesActivas } from "../lib/series";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface Props {
  /** Null: una nueva. */
  caja: Caja | null;
  /** El código que se propone para una nueva. */
  codigo: string;
  pestana?: string;
  onCerrar: () => void;
  onGuardado: (mensaje: string) => void;
  /** Se ha abierto o dado de baja sin cerrar la ficha. */
  onCambio: () => void;
}

const METODOS = ["Efectivo", "Tarjeta", "Bizum", "Transferencia", "Cheque"];
const formulario = (c: Caja | null, codigo: string) => ({
  codigo: c?.codigo ?? codigo, nombre: c?.nombre ?? "", almacenId: c?.almacenId ?? "", centroCosteId: c?.centroCosteId ?? "", serieTickets: c?.serieTickets ?? "", serieFacturas: c?.serieFacturas ?? "",
  fondoHabitual: String(c?.fondoHabitual ?? 0), efectivoMaximo: c?.efectivoMaximo == null ? "" : String(c.efectivoMaximo), metodos: c?.metodos ?? [], arqueoCiego: c?.arqueoCiego ?? false, observaciones: c?.observaciones ?? "", subcuenta: c?.subcuenta ?? "",
});

/** Ficha de una caja: qué es, cómo se cobra en ella y sus cierres. */
export function FichaCaja({ caja, codigo, pestana, onCerrar, onGuardado, onCambio }: Props) {
  const toast = useToast();
  const [actual, setActual] = useState(caja);
  const [form, setForm] = useState(() => formulario(caja, codigo));
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [metodos, setMetodos] = useState(METODOS);
  const [dialogo, setDialogo] = useState<"abrir" | "baja" | "eliminar" | null>(null);
  const centros = useCentrosCoste();
  const series = useSeriesActivas();
  const gestiona = sesion.tienePermiso("caja.gestionar");
  const cobra = sesion.tienePermiso("cobro.registrar");
  const set = <K extends keyof typeof form>(campo: K, valor: (typeof form)[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  useEffect(() => {
    void leerAlmacenes().then(setAlmacenes);
    api.get<OpcionesMostrador>("/tickets/opciones").then((o) => { if (Array.isArray(o?.metodos)) setMetodos(o.metodos); }).catch(() => undefined);
  }, []);

  async function guardar() {
    const cifra = (texto: string) => (texto.trim() === "" ? null : Number(texto));
    if (!form.codigo.trim() || !form.nombre.trim()) throw new ErrorFicha("Indica el código y el nombre.", "datos");
    const datos = {
      codigo: form.codigo.trim(), nombre: form.nombre.trim(), almacenId: form.almacenId || null, centroCosteId: form.centroCosteId || null, serieTickets: form.serieTickets.trim() || null, serieFacturas: form.serieFacturas.trim() || null,
      fondoHabitual: cifra(form.fondoHabitual) ?? 0, efectivoMaximo: cifra(form.efectivoMaximo), metodos: form.metodos, arqueoCiego: form.arqueoCiego, observaciones: form.observaciones.trim() || null, subcuenta: form.subcuenta.trim() || null,
    };
    try {
      if (actual) await api.put(`/cajas/${actual.id}`, datos);
      else await api.post("/cajas", datos);
    } catch (e) {
      const codigoError = (e as { codigo?: string }).codigo ?? "";
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", /serie|importe|maximo|metodos/.test(codigoError) ? "cobros" : "datos");
    }
    onGuardado(actual ? "Caja guardada." : `Caja «${datos.nombre}» dada de alta.`);
  }

  async function estado(accion: "baja" | "reactivar") {
    try {
      setActual(await api.post<Caja>(`/cajas/${actual!.id}/${accion}`));
      setDialogo(null);
      onCambio();
    } catch (e) {
      setDialogo(null);
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }

  // Con todas marcadas o con ninguna es lo mismo: se cobra con cualquiera.
  const marcado = (m: string) => form.metodos.length === 0 || form.metodos.includes(m);
  const marcar = (m: string, si: boolean) => { const quedan = metodos.filter((x) => (x === m ? si : marcado(x))); if (quedan.length > 0) set("metodos", quedan.length === metodos.length ? [] : quedan); };

  const pestanas = [
    {
      id: "datos", titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código" id="cj_codigo" ancho={1} obligatorio><input id="cj_codigo" maxLength={20} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} /></Campo>
          <Campo etiqueta="Nombre" id="cj_nombre" ancho={3} obligatorio><input id="cj_nombre" maxLength={80} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} /></Campo>
          <Campo etiqueta="Almacén de venta" id="cj_almacen">
            <SelectorMaestro id="cj_almacen" valor={form.almacenId} onCambio={(v) => set("almacenId", v)} vacioTexto="El principal" opciones={almacenes.map((a) => ({ id: a.id, nombre: a.nombre }))} />
          </Campo>
          <Campo etiqueta="Cuenta contable" id="cj_cuenta"><input id="cj_cuenta" className="mono" maxLength={12} placeholder="Automático" value={form.subcuenta} onChange={(e) => set("subcuenta", e.target.value)} /></Campo>
          {(centros.length > 0 || form.centroCosteId) && (
            <Campo etiqueta="Centro de coste" id="cj_centro" ancho={3}>
              <SelectorMaestro id="cj_centro" valor={form.centroCosteId} onCambio={(v) => set("centroCosteId", v)} vacioTexto="Según artículo" opciones={centros.map((c) => ({ id: c.id, nombre: textoCentro(c) }))} />
            </Campo>
          )}
          <Campo etiqueta="Observaciones" id="cj_obs" ancho={6}><textarea id="cj_obs" rows={3} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} /></Campo>
        </div>
      ),
    },
    {
      id: "cobros", titulo: "Cobros",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Fondo habitual (€)" id="cj_fondo"><input id="cj_fondo" type="number" step="0.01" min="0" value={form.fondoHabitual} onChange={(e) => set("fondoHabitual", e.target.value)} /></Campo>
          <Campo etiqueta="Avisar si supera (€)" id="cj_maximo"><input id="cj_maximo" type="number" step="0.01" min="0" value={form.efectivoMaximo} onChange={(e) => set("efectivoMaximo", e.target.value)} /></Campo>
          <Campo etiqueta="Serie de los tickets" id="cj_tickets"><SelectorSerie id="cj_tickets" series={series.filter((s) => s.tipoDocumento === "Ticket")} valor={form.serieTickets} onCambio={(v) => set("serieTickets", v)} vacio="La general" /></Campo>
          <Campo etiqueta="Serie de las facturas" id="cj_facturas"><SelectorSerie id="cj_facturas" series={series.filter((s) => s.tipoDocumento === "Factura")} valor={form.serieFacturas} onCambio={(v) => set("serieFacturas", v)} vacio="La general" /></Campo>
          {sesion.tienePermiso("empresa.ajustes") && <p className="nota-campo nota-fila" role="note">Para numerar por separado los documentos de esta caja, crea antes sus <Enlace a="/series">series</Enlace>.</p>}
          <fieldset className="campo ancho-6 grupo-casillas">
            <legend>Formas de pago admitidas</legend>
            {metodos.map((m) => <label key={m} className="casilla"><input type="checkbox" checked={marcado(m)} onChange={(e) => marcar(m, e.target.checked)} /><span>{m}</span></label>)}
          </fieldset>
          <div className="campo campo-casilla ancho-6">
            <label className="casilla" htmlFor="cj_ciegas"><input id="cj_ciegas" type="checkbox" checked={form.arqueoCiego} onChange={(e) => set("arqueoCiego", e.target.checked)} />Arqueo a ciegas</label>
          </div>
        </div>
      ),
    },
    ...(actual && cobra && actual.cierres + (actual.turno ? 1 : 0) > 0 ? [{ id: "cierres", titulo: "Cierres", contenido: <UltimosCierres cajaId={actual.id} /> }] : []),
  ];

  return (
    <>
      <Ficha titulo={actual ? actual.nombre : "Nueva caja"} pestanas={pestanas} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} onGuardar={guardar} onCerrar={onCerrar} soloLectura={!gestiona}
        subtitulo={actual ? (
          <>
            {actual.turno ? <span className="pill ok">Abierta</span> : <span className="pill">Cerrada</span>}
            {actual.turno && <span>{actual.turno.abiertoPor}, {fechaHora(actual.turno.abiertoEn)}</span>}
            {!actual.activa && <span className="pill err">De baja</span>}
          </>
        ) : undefined}
        acciones={actual ? (
          <>
            {gestiona && !actual.turno && actual.activa && <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>}
            {gestiona && !actual.activa && <button type="button" className="btn small terciario" onClick={() => void estado("reactivar")}>Reactivar</button>}
            {gestiona && !actual.turno && actual.cierres === 0 && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>}
            {cobra && actual.turno && <Enlace a={`/cierres-caja/${actual.turno.id}`} className="btn small secondary">Ver progreso</Enlace>}
            {cobra && !actual.turno && actual.activa && <button type="button" className="btn small secondary" onClick={() => setDialogo("abrir")}>Abrir la caja</button>}
          </>
        ) : undefined} />
      {dialogo === "abrir" && actual && <AbrirCaja caja={actual} onCerrar={() => setDialogo(null)} onHecho={(c) => { setActual(c); setDialogo(null); onCambio(); toast(`Caja «${c.nombre}» abierta.`, "ok"); }} />}
      {dialogo === "baja" && actual && (
        <Confirmacion titulo={`Dar de baja «${actual.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => estado("baja")} onCancelar={() => setDialogo(null)}>No se puede abrir hasta que se reactive. Los cierres se conservan.</Confirmacion>
      )}
      {dialogo === "eliminar" && actual && (
        <Confirmacion titulo={`Eliminar «${actual.nombre}»`} textoAceptar="Eliminar" onAceptar={async () => { await api.del(`/cajas/${actual.id}`); onGuardado(`Caja «${actual.nombre}» eliminada.`); }} onCancelar={() => setDialogo(null)}>Caja sin uso: se elimina definitivamente.</Confirmacion>
      )}
    </>
  );
}

/** Las últimas veces que se ha abierto y cerrado. */
function UltimosCierres({ cajaId }: { cajaId: string }) {
  const [turnos, setTurnos] = useState<ResumenTurno[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api.get<ResumenTurno[]>(`/cajas/cierres?cajaId=${cajaId}`).then((l) => setTurnos(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message)); }, [cajaId]);
  if (!turnos) return error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
  return (
    <>
      <table className="tabla-ficha" aria-label="Últimos cierres">
        <thead><tr><th>Cierre</th><th>Abierta</th><th>Cerrada</th><th className="num">Cobrado</th><th className="num">Diferencia</th></tr></thead>
        <tbody>
          {turnos.slice(0, 15).map((t) => (
            <tr key={t.id}>
              <td data-titulo="Cierre"><Enlace a={`/cierres-caja/${t.id}`} className="entero">{t.numero}</Enlace></td><td data-titulo="Abierta">{fechaHora(t.abiertoEn)}</td><td data-titulo="Cerrada">{t.cerradoEn ? fechaHora(t.cerradoEn) : "Abierta"}</td>
              <td data-titulo="Cobrado" className="num">{t.cobrado === null ? "" : eur(t.cobrado)}</td><td data-titulo="Diferencia" className={`num${t.diferencia ? " mal" : ""}`}>{t.diferencia === null ? "" : textoDiferencia(t.diferencia, eur)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {turnos.length > 15 && <p><Enlace a={`/cierres-caja?cajaId=${cajaId}`}>Ver los {turnos.length}</Enlace></p>}
    </>
  );
}
