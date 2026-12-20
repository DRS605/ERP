import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { dia, fecha } from "../lib/format";
import { sesion } from "../lib/sesion";
import type { AmbitoBloqueo, BloqueoTercero, NivelBloqueo, ProcesoBloqueado } from "../lib/tipos";
import { Confirmacion } from "./BajaTercero";
import { Campo } from "./Ficha";

/** Desde qué lado se mira al tercero: su ficha de cliente o la de proveedor/acreedor. */
export type RolBloqueo = "cliente" | "proveedor";

/** Permiso que exige la API para poner, cambiar o levantar bloqueos. */
export const PERMISO_BLOQUEAR = "tercero.bloquear";

/** Cómo se nombra cada proceso en la tabla («Afecta a»). */
export const NOMBRES_PROCESO: Record<ProcesoBloqueado, string> = {
  Todo: "Todo",
  Ventas: "Ventas",
  Presupuestos: "Presupuestos",
  PedidosVenta: "Pedidos de venta",
  AlbaranesVenta: "Albaranes de venta",
  FacturasVenta: "Facturas de venta",
  Cobros: "Cobros por remesa",
  Compras: "Compras",
  PedidosCompra: "Pedidos de compra",
  RecepcionesCompra: "Recepciones de compra",
  FacturasCompra: "Facturas de compra",
  Pagos: "Pagos",
};

/** Opciones del desplegable «Afecta a» según la ficha: lo de su lado y «Todo». */
const OPCIONES_PROCESO: Record<RolBloqueo, { valor: ProcesoBloqueado; texto: string }[]> = {
  cliente: [
    { valor: "Ventas", texto: "Todas las ventas (presupuestos, pedidos, albaranes y facturas)" },
    { valor: "Presupuestos", texto: "Solo presupuestos" },
    { valor: "PedidosVenta", texto: "Solo pedidos de venta" },
    { valor: "AlbaranesVenta", texto: "Solo albaranes (entregas)" },
    { valor: "FacturasVenta", texto: "Solo facturas y tickets" },
    { valor: "Cobros", texto: "Cobros por remesa (no se domicilian sus recibos)" },
    { valor: "Todo", texto: "Todo: ventas, compras, cobros y pagos" },
  ],
  proveedor: [
    { valor: "Compras", texto: "Todas las compras (pedidos, recepciones y facturas)" },
    { valor: "PedidosCompra", texto: "Solo pedidos de compra" },
    { valor: "RecepcionesCompra", texto: "Solo recepciones de mercancía" },
    { valor: "FacturasCompra", texto: "Solo facturas de compra y gastos" },
    { valor: "Pagos", texto: "Pagos (transferencias, confirming y pagos manuales)" },
    { valor: "Todo", texto: "Todo: compras, ventas, pagos y cobros" },
  ],
};

/** Ámbitos que se ven desde cada ficha o lista: lo de su lado y lo que afecta a todo. */
const AMBITOS: Record<RolBloqueo, AmbitoBloqueo[]> = { cliente: ["Venta", "Todo"], proveedor: ["Compra", "Todo"] };

export const afectaA = (rol: RolBloqueo, b: Pick<BloqueoTercero, "ambito">) => AMBITOS[rol].includes(b.ambito);

/** Hoy en la hora local como AAAA-MM-DD, para comparar con las fechas de vigencia. */
function hoyIso() {
  const d = new Date();
  const dos = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${dos(d.getMonth() + 1)}-${dos(d.getDate())}`;
}

/** Estado legible de un bloqueo: vigente, programado (aún no empieza), caducado o levantado. */
export function estadoBloqueo(b: BloqueoTercero, hoy = hoyIso()): { texto: string; clase: string } {
  if (!b.activo) {
    const quien = b.levantadoPor ? ` por ${b.levantadoPor}` : "";
    const cuando = b.levantadoEn ? ` el ${dia(b.levantadoEn)}` : "";
    return { texto: `Levantado${quien}${cuando}`, clase: "" };
  }
  if (b.fechaInicio && b.fechaInicio.slice(0, 10) > hoy) return { texto: `Programado desde ${fecha(b.fechaInicio)}`, clase: "warn" };
  if (b.fechaFin && b.fechaFin.slice(0, 10) < hoy) return { texto: `Caducado el ${fecha(b.fechaFin)}`, clase: "" };
  return { texto: "Vigente", clase: b.nivel === "Bloqueo" ? "err" : "warn" };
}

function vigencia(b: BloqueoTercero) {
  if (b.fechaInicio && b.fechaFin) return `Del ${fecha(b.fechaInicio)} al ${fecha(b.fechaFin)}`;
  if (b.fechaInicio) return `Desde ${fecha(b.fechaInicio)}`;
  if (b.fechaFin) return `Hasta ${fecha(b.fechaFin)}`;
  return "Indefinida";
}

/** Bloqueos y avisos de un sujeto (todos, también los levantados) para su ficha. */
export function useBloqueos(sujetoId: string | null | undefined) {
  const [lista, setLista] = useState<BloqueoTercero[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [cargado, setCargado] = useState(false);

  const recargar = useCallback(async () => {
    if (!sujetoId) {
      setLista([]);
      return;
    }
    try {
      const datos = await api.get<BloqueoTercero[]>(`/sujetos/${sujetoId}/bloqueos`);
      setLista(Array.isArray(datos) ? datos : []);
      setError(null);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudieron leer los bloqueos.");
    } finally {
      setCargado(true);
    }
  }, [sujetoId]);

  useEffect(() => {
    void recargar();
  }, [recargar]);

  return { sujetoId: sujetoId ?? null, lista, error, cargado, recargar };
}

export type EstadoBloqueos = ReturnType<typeof useBloqueos>;

/** Lo que hoy pesa sobre el tercero desde esta ficha: bloqueos y avisos vigentes de su lado. */
export function vigentesDe(rol: RolBloqueo, lista: BloqueoTercero[]) {
  const vigentes = lista.filter((b) => b.vigente && afectaA(rol, b));
  return { bloqueos: vigentes.filter((b) => b.nivel === "Bloqueo"), avisos: vigentes.filter((b) => b.nivel === "Aviso") };
}

/** Marca para la cabecera de la ficha o la fila de una lista: «Bloqueado» (rojo) o «Con aviso» (ámbar), con los motivos al pasar el ratón. */
export function MarcaBloqueo({ rol, lista, clase = "" }: { rol: RolBloqueo; lista: BloqueoTercero[]; clase?: string }) {
  const { bloqueos, avisos } = vigentesDe(rol, lista);
  const motivos = (xs: BloqueoTercero[]) => xs.map((b) => `${NOMBRES_PROCESO[b.proceso]}: ${b.motivo}`).join("\n");
  if (bloqueos.length > 0) {
    const titulo = bloqueos.length === 1 && bloqueos[0].proceso !== "Todo" ? `Bloqueado · ${NOMBRES_PROCESO[bloqueos[0].proceso].toLowerCase()}` : "Bloqueado";
    return <span className={`pill err ${clase}`.trim()} title={motivos(bloqueos)}>{titulo}</span>;
  }
  if (avisos.length > 0) return <span className={`pill warn ${clase}`.trim()} title={motivos(avisos)}>Con aviso</span>;
  return null;
}

/** Bloqueos y avisos vigentes de toda la empresa, por sujeto, para marcar las listas. */
export function useBloqueosVigentes(recarga: unknown) {
  const [porSujeto, setPorSujeto] = useState<Map<string, BloqueoTercero[]>>(new Map());
  useEffect(() => {
    let vivo = true;
    api
      .get<BloqueoTercero[]>("/sujetos/bloqueos/vigentes")
      .then((datos) => {
        if (!vivo) return;
        const mapa = new Map<string, BloqueoTercero[]>();
        for (const b of Array.isArray(datos) ? datos : []) mapa.set(b.sujetoId, [...(mapa.get(b.sujetoId) ?? []), b]);
        setPorSujeto(mapa);
      })
      .catch(() => vivo && setPorSujeto(new Map()));
    return () => {
      vivo = false;
    };
  }, [recarga]);
  return porSujeto;
}

/** ¿Tiene el tercero algún bloqueo o aviso vigente de su lado? (filtro «Con bloqueo» de las listas). */
export function tieneBloqueo(rol: RolBloqueo, porSujeto: Map<string, BloqueoTercero[]>, sujetoId: string | null | undefined) {
  if (!sujetoId) return false;
  const { bloqueos, avisos } = vigentesDe(rol, porSujeto.get(sujetoId) ?? []);
  return bloqueos.length + avisos.length > 0;
}

interface Formulario {
  id: string | null;
  nivel: NivelBloqueo;
  proceso: ProcesoBloqueado;
  motivo: string;
  fechaInicio: string;
  fechaFin: string;
}

const nuevo = (rol: RolBloqueo): Formulario => ({
  id: null,
  nivel: "Bloqueo",
  proceso: rol === "cliente" ? "Ventas" : "Compras",
  motivo: "",
  fechaInicio: "",
  fechaFin: "",
});

interface PropsPestana {
  estado: EstadoBloqueos;
  rol: RolBloqueo;
  prefijo: string;
  /** Cómo se nombra al tercero en los textos: «el cliente», «el proveedor», «el acreedor». */
  articulo: string;
  /** Han cambiado los bloqueos: la lista de detrás refresca sus marcas. */
  onCambio?: () => void;
}

/**
 * Pestaña Bloqueos de la ficha de un cliente o proveedor. Un bloqueo impide las operaciones del proceso que cubre
 * (con su motivo); un aviso las deja hacer y muestra el motivo a quien opera. Se aplican al momento, sin esperar a
 * «Guardar» la ficha, y al levantarlos quedan en el histórico con quién y cuándo.
 */
export function PestanaBloqueos({ estado, rol, prefijo, articulo, onCambio }: PropsPestana) {
  const puede = sesion.tienePermiso(PERMISO_BLOQUEAR);
  const [form, setForm] = useState<Formulario | null>(null);
  const [guardando, setGuardando] = useState(false);
  const [errorForm, setErrorForm] = useState<string | null>(null);
  const [levantando, setLevantando] = useState<BloqueoTercero | null>(null);
  const hoy = hoyIso();

  const activos = useMemo(() => estado.lista.filter((b) => b.activo), [estado.lista]);
  const levantados = useMemo(() => estado.lista.filter((b) => !b.activo), [estado.lista]);

  const set = <K extends keyof Formulario>(k: K, v: Formulario[K]) => setForm((f) => (f ? { ...f, [k]: v } : f));

  async function guardar() {
    if (!form || !estado.sujetoId) return;
    if (!form.motivo.trim()) {
      setErrorForm("Indica el motivo: es lo que verá quien intente operar.");
      return;
    }
    if (form.fechaInicio && form.fechaFin && form.fechaFin < form.fechaInicio) {
      setErrorForm("La fecha «hasta» no puede ser anterior a «desde».");
      return;
    }
    setGuardando(true);
    setErrorForm(null);
    const datos = {
      proceso: form.proceso,
      nivel: form.nivel,
      motivo: form.motivo.trim(),
      fechaInicio: form.fechaInicio || null,
      fechaFin: form.fechaFin || null,
    };
    try {
      if (form.id) await api.put(`/sujetos/bloqueos/${form.id}`, datos);
      else await api.post(`/sujetos/${estado.sujetoId}/bloqueos`, datos);
      setForm(null);
      await estado.recargar();
      onCambio?.();
    } catch (e) {
      setErrorForm(e instanceof Error ? e.message : "No se pudo guardar el bloqueo.");
    } finally {
      setGuardando(false);
    }
  }

  async function levantar(b: BloqueoTercero) {
    await api.del(`/sujetos/bloqueos/${b.id}`);
    setLevantando(null);
    await estado.recargar();
    onCambio?.();
  }

  const opciones = form
    ? OPCIONES_PROCESO[rol].some((o) => o.valor === form.proceso)
      ? OPCIONES_PROCESO[rol]
      : [...OPCIONES_PROCESO[rol], { valor: form.proceso, texto: NOMBRES_PROCESO[form.proceso] }]
    : [];

  let formulario: ReactNode = null;
  if (form) {
    formulario = (
      <fieldset className="editor-elemento">
        <legend>{form.id ? "Cambiar bloqueo" : "Nuevo bloqueo o aviso"}</legend>
        <div className="rejilla">
          <div className="campo ancho-3">
            <label id={`${prefijo}_bq_nivel`}>Tipo</label>
            <div className="segmentado" role="group" aria-labelledby={`${prefijo}_bq_nivel`}>
              {(["Bloqueo", "Aviso"] as const).map((n) => (
                <button key={n} type="button" className={form.nivel === n ? "activo" : ""} aria-pressed={form.nivel === n} onClick={() => set("nivel", n)}>
                  {n}
                </button>
              ))}
            </div>
          </div>
          <Campo etiqueta="Afecta a" id={`${prefijo}_bq_proceso`} ancho={3}>
            <select id={`${prefijo}_bq_proceso`} value={form.proceso} onChange={(e) => set("proceso", e.target.value as ProcesoBloqueado)}>
              {opciones.map((o) => (
                <option key={o.valor} value={o.valor}>{o.texto}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Motivo" id={`${prefijo}_bq_motivo`} ancho={6}>
            <input id={`${prefijo}_bq_motivo`} maxLength={400} value={form.motivo} onChange={(e) => set("motivo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Desde" id={`${prefijo}_bq_desde`}>
            <input id={`${prefijo}_bq_desde`} type="date" value={form.fechaInicio} onChange={(e) => set("fechaInicio", e.target.value)} />
          </Campo>
          <Campo etiqueta="Hasta" id={`${prefijo}_bq_hasta`}>
            <input id={`${prefijo}_bq_hasta`} type="date" value={form.fechaFin} onChange={(e) => set("fechaFin", e.target.value)} />
          </Campo>
        </div>
        <p className="nota-campo">
          {form.nivel === "Bloqueo"
            ? `Mientras esté vigente no se podrá operar con ${articulo} en lo que cubre; quien lo intente verá el motivo.`
            : `Se podrá operar con ${articulo}, pero quien lo haga verá el motivo.`}
          {" "}Sin fechas, rige desde hoy hasta que se levante.
        </p>
        <div className="pie-lista">
          {errorForm && <span className="ficha-error" role="alert">{errorForm}</span>}
          <button type="button" className="btn small secondary" onClick={() => { setForm(null); setErrorForm(null); }}>Cancelar</button>
          <button type="button" className="btn small" onClick={guardar} disabled={guardando}>
            {guardando ? "Guardando…" : form.id ? "Guardar cambios" : form.nivel === "Bloqueo" ? "Bloquear" : "Poner aviso"}
          </button>
        </div>
      </fieldset>
    );
  }

  return (
    <>
      {estado.error && <p className="ficha-error" role="alert">{estado.error}</p>}
      {activos.length > 0 ? (
        <table className="tabla-ficha">
          <thead>
            <tr>
              <th>Tipo</th><th style={{ whiteSpace: "nowrap" }}>Afecta a</th><th>Motivo</th><th>Vigencia</th><th>Estado</th><th>Puesto por</th>
              <th><span className="oculto">Acciones</span></th>
            </tr>
          </thead>
          <tbody>
            {activos.map((b) => {
              const e = estadoBloqueo(b, hoy);
              return (
                <tr key={b.id}>
                  <td><span className={`pill ${b.nivel === "Bloqueo" ? "err" : "warn"}`}>{b.nivel === "Bloqueo" ? "Bloqueo" : "Aviso"}</span></td>
                  <td>{NOMBRES_PROCESO[b.proceso]}</td>
                  <td>{b.motivo}</td>
                  <td>{vigencia(b)}</td>
                  <td>{e.clase ? <span className={`pill ${e.clase}`}>{e.texto}</span> : e.texto}</td>
                  <td>{b.creadoPor ? `${b.creadoPor}${b.creadoEn ? ` · ${dia(b.creadoEn)}` : ""}` : dia(b.creadoEn) || "—"}</td>
                  <td className="acciones-fila">
                    {puede && !form && (
                      <>
                        <button
                          type="button"
                          className="btn small ghost"
                          onClick={() =>
                            setForm({
                              id: b.id,
                              nivel: b.nivel,
                              proceso: b.proceso,
                              motivo: b.motivo,
                              fechaInicio: b.fechaInicio?.slice(0, 10) ?? "",
                              fechaFin: b.fechaFin?.slice(0, 10) ?? "",
                            })
                          }
                        >
                          Cambiar
                        </button>
                        <button type="button" className="btn small ghost" onClick={() => setLevantando(b)}>Levantar</button>
                      </>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      ) : (
        estado.cargado && !form && <p className="vacio-ficha">Sin bloqueos ni avisos: se puede operar con {articulo} con normalidad.</p>
      )}

      {formulario}

      {puede && !form && (
        <div className="pie-lista">
          <button type="button" className="btn small secondary" id={`${prefijo}_nuevo_bloqueo`} onClick={() => { setForm(nuevo(rol)); setErrorForm(null); }}>
            + Bloquear o poner aviso
          </button>
        </div>
      )}

      {levantados.length > 0 && (
        <>
          <h3 className="seccion-ficha">Histórico</h3>
          <div className="tabla-acotada">
            <table className="tabla-ficha">
              <thead>
                <tr><th>Tipo</th><th style={{ whiteSpace: "nowrap" }}>Afecta a</th><th>Motivo</th><th>Vigencia</th><th>Puesto por</th><th>Levantado</th></tr>
              </thead>
              <tbody>
                {levantados.map((b) => (
                  <tr key={b.id}>
                    <td>{b.nivel === "Bloqueo" ? "Bloqueo" : "Aviso"}</td>
                    <td>{NOMBRES_PROCESO[b.proceso]}</td>
                    <td>{b.motivo}</td>
                    <td>{vigencia(b)}</td>
                    <td>{b.creadoPor ?? "—"}{b.creadoEn ? ` · ${dia(b.creadoEn)}` : ""}</td>
                    <td>{[b.levantadoPor, dia(b.levantadoEn)].filter(Boolean).join(" · ") || "—"}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {levantando && (
        <Confirmacion
          titulo={`Levantar ${levantando.nivel === "Bloqueo" ? "el bloqueo" : "el aviso"} de ${NOMBRES_PROCESO[levantando.proceso].toLowerCase()}`}
          textoAceptar="Levantar"
          onAceptar={() => levantar(levantando)}
          onCancelar={() => setLevantando(null)}
        >
          {levantando.nivel === "Bloqueo"
            ? `Se podrá volver a operar con ${articulo} en ${NOMBRES_PROCESO[levantando.proceso].toLowerCase()}.`
            : "Dejará de mostrarse el aviso."}{" "}
          Queda en el histórico con quién y cuándo lo levantó.
        </Confirmacion>
      )}
    </>
  );
}
