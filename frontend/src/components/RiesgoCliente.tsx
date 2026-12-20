import { useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { eur, fecha } from "../lib/format";
import type { AvalCliente, EstadoRiesgo, RiesgoCliente } from "../lib/tipos";
import { Campo } from "./Ficha";

// Riesgo de un cliente (T3c): su límite con el motivo de cada cambio, lo que debe y lo que tiene pedido,
// cuánto le queda, y los avales que lo respaldan. Lo cambia quien tiene permiso para gestionar el riesgo.

export const PERMISO_RIESGO = "riesgo.gestionar";

export const ESTADOS_RIESGO: Record<EstadoRiesgo, { nombre: string; clase: string }> = {
  SinLimite: { nombre: "Sin límite", clase: "" },
  Holgado: { nombre: "Holgado", clase: "ok" },
  CercaDelLimite: { nombre: "Cerca del límite", clase: "warn" },
  Superado: { nombre: "Límite superado", clase: "err" },
};

interface FilaAval {
  clave: string;
  entidad: string;
  importe: string;
  referencia: string;
  fechaInicio: string;
  fechaVencimiento: string;
  notas: string;
  vigente?: boolean;
}

let contador = 0;
const nuevaClave = () => `a${++contador}`;
const s = (v: string | null | undefined) => v ?? "";
const t = (v: string) => (v.trim() === "" ? null : v.trim());

/** Importe tecleado en español: «1.500,50», «1500,5» o «1500.5». NaN si no es un número. */
export function leerImporte(v: string): number {
  const limpio = v.trim().replace(/\s|€/g, "");
  if (limpio === "") return NaN;
  if (limpio.includes(",")) return Number(limpio.replace(/\./g, "").replace(",", "."));
  if (/^\d{1,3}(\.\d{3})+$/.test(limpio)) return Number(limpio.replace(/\./g, ""));
  return Number(limpio);
}

const filaDesde = (a: AvalCliente): FilaAval => ({
  clave: nuevaClave(),
  entidad: a.entidad,
  importe: String(a.importe).replace(".", ","),
  referencia: s(a.referencia),
  fechaInicio: s(a.fechaInicio),
  fechaVencimiento: s(a.fechaVencimiento),
  notas: s(a.notas),
  vigente: a.vigente,
});

const datosAval = (f: FilaAval) => ({
  entidad: f.entidad.trim(),
  importe: leerImporte(f.importe),
  referencia: t(f.referencia),
  fechaInicio: t(f.fechaInicio),
  fechaVencimiento: t(f.fechaVencimiento),
  notas: t(f.notas),
});

const firma = (filas: FilaAval[]) => JSON.stringify(filas.map(datosAval));

/** Error al revisar el riesgo antes de guardar, con la pestaña en la que corregirlo. */
export interface FalloRiesgo {
  mensaje: string;
  pestana: "riesgo" | "avales";
}

/**
 * Estado editable del riesgo de un cliente: el límite (con el motivo si cambia) y los avales. Carga el
 * riesgo del cliente al abrir la ficha; en un alta no hay nada que cargar.
 */
export function useRiesgoCliente(clienteId: string | null | undefined, apertura: number) {
  const puedeGestionar = sesion.tienePermiso(PERMISO_RIESGO);
  const [datos, setDatos] = useState<RiesgoCliente | null>(null);
  const [cargando, setCargando] = useState(false);
  const [error, setError] = useState("");
  const [limite, setLimite] = useState("");
  const [motivo, setMotivo] = useState("");
  const [avales, setAvales] = useState<FilaAval[]>([]);
  const [original, setOriginal] = useState<{ limite: number | null; avales: string }>({ limite: null, avales: "[]" });

  // Un alta que se guardó a medias (el cliente ya existe, falló otra cosa) sigue en la misma apertura de la
  // ficha: se cargan los datos guardados sin perder lo que el usuario tiene escrito.
  const anterior = useRef<{ apertura: number; id: string | null }>({ apertura: -1, id: null });

  useEffect(() => {
    const continua = anterior.current.apertura === apertura && anterior.current.id === null && !!clienteId;
    anterior.current = { apertura, id: clienteId ?? null };
    setDatos(null);
    setError("");
    if (!continua) {
      setLimite("");
      setMotivo("");
      setAvales([]);
      setOriginal({ limite: null, avales: "[]" });
    }
    if (!clienteId) return;
    let vigente = true;
    setCargando(true);
    api
      .get<RiesgoCliente>(`/clientes/${clienteId}/riesgo`)
      .then((r) => {
        if (!vigente || !r) return;
        const filas = (r.avales ?? []).map(filaDesde);
        setDatos(r);
        setOriginal({ limite: r.limite ?? null, avales: firma(filas) });
        if (!continua) {
          setLimite(r.limite == null ? "" : String(r.limite).replace(".", ","));
          setAvales(filas);
        }
      })
      .catch((e: Error) => vigente && setError(e.message))
      .finally(() => vigente && setCargando(false));
    return () => {
      vigente = false;
    };
  }, [clienteId, apertura]);

  /** Límite tecleado: null = sin límite (vacío o 0), NaN si no es un importe. */
  const limiteNuevo = (): number | null => {
    if (limite.trim() === "") return null;
    const n = leerImporte(limite);
    return n === 0 ? null : n;
  };
  const cambiaLimite = () => {
    const n = limiteNuevo();
    return n === null ? original.limite !== null : Number.isNaN(n) || Math.round(n * 100) !== Math.round((original.limite ?? -1) * 100);
  };
  const cambianAvales = () => firma(avales) !== original.avales;

  function revisar(esAlta: boolean): FalloRiesgo | null {
    const n = limiteNuevo();
    if (n !== null && (Number.isNaN(n) || n < 0)) return { mensaje: "El límite de riesgo debe ser un importe positivo (vacío o 0 = sin límite).", pestana: "riesgo" };
    if (!esAlta && cambiaLimite() && !motivo.trim()) return { mensaje: "Indica el motivo del cambio de límite de riesgo.", pestana: "riesgo" };
    for (const [i, a] of avales.entries()) {
      if (!a.entidad.trim()) return { mensaje: `Aval ${i + 1}: indica la entidad que lo concede.`, pestana: "avales" };
      const importe = leerImporte(a.importe);
      if (Number.isNaN(importe) || importe <= 0) return { mensaje: `Aval ${i + 1}: el importe debe ser mayor que cero.`, pestana: "avales" };
      if (a.fechaInicio && a.fechaVencimiento && a.fechaVencimiento < a.fechaInicio)
        return { mensaje: `Aval ${i + 1}: el vencimiento no puede ser anterior al inicio.`, pestana: "avales" };
    }
    return null;
  }

  /** Lo que va en el alta del cliente: el límite y el motivo. */
  function cuerpoAlta() {
    return { limiteRiesgo: limiteNuevo(), motivoCambioLimite: t(motivo) };
  }

  /** Guarda lo que haya cambiado (en un alta, el límite ya fue con la ficha). */
  async function guardar(id: string, esAlta: boolean) {
    if (!puedeGestionar) return;
    if (!esAlta && cambiaLimite()) {
      await api.put(`/clientes/${id}/limite-riesgo`, { limite: limiteNuevo(), motivo: t(motivo) });
    }
    if (cambianAvales()) {
      await api.put(`/clientes/${id}/avales`, { avales: avales.map(datosAval) });
    }
  }

  return {
    puedeGestionar, datos, cargando, error, limite, setLimite, motivo, setMotivo, avales, setAvales,
    cambiaLimite, revisar, cuerpoAlta, guardar,
  };
}

export type EstadoRiesgoCliente = ReturnType<typeof useRiesgoCliente>;

interface PropsPestana {
  riesgo: EstadoRiesgoCliente;
  prefijo: string;
  esAlta: boolean;
}

function Cifra({ titulo, valor, detalle, tono }: { titulo: string; valor: string; detalle?: string; tono?: "neg" | "pos" }) {
  return (
    <div className="cifra-riesgo">
      <span className="cifra-titulo">{titulo}</span>
      <strong className={tono ? `cifra-valor ${tono}` : "cifra-valor"}>{valor}</strong>
      {detalle && <span className="cifra-detalle">{detalle}</span>}
    </div>
  );
}

/** Pestaña «Riesgo»: límite, cifras, desglose y documentos pendientes. */
export function PestanaRiesgo({ riesgo, prefijo, esAlta }: PropsPestana) {
  const d = riesgo.datos;
  const id = (x: string) => `${prefijo}_${x}`;
  const estado = d ? ESTADOS_RIESGO[d.estado] : null;
  const porcentaje = d?.porcentajeConsumido ?? null;

  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Límite de riesgo (€)" id={id("limite")}>
          <input id={id("limite")} inputMode="decimal" className="num" value={riesgo.limite} placeholder="Sin límite"
            disabled={!riesgo.puedeGestionar} onChange={(e) => riesgo.setLimite(e.target.value)} />
        </Campo>
        {!esAlta && riesgo.cambiaLimite() && (
          <Campo etiqueta="Motivo del cambio de límite" id={id("motivo")} ancho={4}>
            <input id={id("motivo")} maxLength={200} value={riesgo.motivo} onChange={(e) => riesgo.setMotivo(e.target.value)} />
          </Campo>
        )}
      </div>
      {!riesgo.puedeGestionar && <p className="vacio-ficha">El límite y los avales los cambia quien tiene permiso para gestionar el riesgo de clientes.</p>}
      {riesgo.error && <p className="aviso error" role="alert">{riesgo.error}</p>}
      {riesgo.cargando && <p className="vacio-ficha">Calculando el riesgo…</p>}

      {d && (
        <>
          <div className="cifras-riesgo" aria-label="Situación del riesgo">
            <Cifra titulo="Riesgo actual" valor={eur(d.riesgo)} detalle={`a ${fecha(d.aLaFecha)}`} />
            <Cifra
              titulo="Disponible"
              valor={d.disponible == null ? "Sin límite" : eur(d.disponible)}
              tono={d.disponible != null && d.disponible < 0 ? "neg" : undefined}
              detalle={d.limite != null ? `de ${eur(d.limite)}` : undefined}
            />
            <Cifra titulo="Vencido" valor={eur(d.vencido)} tono={d.vencido > 0 ? "neg" : undefined} />
            <Cifra titulo="Sin cubrir por avales" valor={eur(d.descubierto)} detalle={d.avalVigente > 0 ? `avales ${eur(d.avalVigente)}` : "sin avales"} />
          </div>
          {porcentaje != null && estado && (
            <div className="barra-riesgo">
              <div className="barra-pista" role="meter" aria-label="Límite consumido" aria-valuemin={0} aria-valuemax={100} aria-valuenow={Math.min(porcentaje, 100)}>
                <div className={`barra-relleno ${estado.clase}`} style={{ width: `${Math.min(porcentaje, 100)}%` }} />
              </div>
              <span>{String(porcentaje).replace(".", ",")} % del límite</span>
              <span className={`pill ${estado.clase}`}>{estado.nombre}</span>
            </div>
          )}

          <h3 className="seccion-ficha">Qué forma el riesgo</h3>
          <table className="tabla-ficha tabla-desglose">
            <tbody>
              <tr><td>Facturas vencidas</td><td className="num">{eur(d.vencido)}</td></tr>
              <tr><td>Facturas por vencer</td><td className="num">{eur(d.porVencer)}</td></tr>
              {d.abonosPendientes !== 0 && <tr><td>Abonos sin compensar</td><td className="num">{eur(d.abonosPendientes)}</td></tr>}
              {d.carteraInicial !== 0 && <tr><td>Cartera inicial pendiente</td><td className="num">{eur(d.carteraInicial)}</td></tr>}
              <tr>
                <td>Servido sin facturar{!d.incluyeServidoSinFacturar && <span className="pill">No suma</span>}</td>
                <td className="num">{eur(d.servidoSinFacturar)}</td>
              </tr>
              <tr>
                <td>Pedido sin servir{!d.incluyePedidosSinServir && <span className="pill">No suma</span>}</td>
                <td className="num">{eur(d.pedidoSinServir)}</td>
              </tr>
              <tr className="fila-total"><td>Riesgo</td><td className="num">{eur(d.riesgo)}</td></tr>
            </tbody>
          </table>

          {(d.facturas.length > 0 || d.pedidos.length > 0 || d.partidasCartera.length > 0) && (
            <>
              <h3 className="seccion-ficha">Documentos pendientes</h3>
              <div className="tabla-acotada">
                <table className="tabla-ficha">
                  <thead>
                    <tr><th>Documento</th><th>Fecha</th><th>Vence</th><th className="num">Pendiente</th><th className="num">Vencido</th></tr>
                  </thead>
                  <tbody>
                    {d.facturas.map((f) => (
                      <tr key={f.id}>
                        <td><span className="mono">{f.numero}</span>{f.pendiente < 0 && <span className="pill">Abono</span>}</td>
                        <td>{fecha(f.fechaEmision)}</td>
                        <td>{f.proximoVencimiento ? fecha(f.proximoVencimiento) : "—"}</td>
                        <td className="num">{eur(f.pendiente)}</td>
                        <td className="num">{f.vencido > 0 ? <span className="neg">{eur(f.vencido)} · {f.diasVencido} d</span> : "—"}</td>
                      </tr>
                    ))}
                    {d.partidasCartera.map((p) => (
                      <tr key={p.id}>
                        <td>Cartera inicial{p.referencia ? <span className="mono"> {p.referencia}</span> : null}</td>
                        <td>{fecha(p.fechaEmision)}</td>
                        <td>{fecha(p.vencimiento)}</td>
                        <td className="num">{eur(p.pendiente)}</td>
                        <td className="num">{p.vencida ? <span className="neg">{eur(p.pendiente)}</span> : "—"}</td>
                      </tr>
                    ))}
                    {d.pedidos.map((p) => (
                      <tr key={p.pedidoId}>
                        <td>Pedido <span className="mono">{p.numeroCompleto}</span></td>
                        <td>{fecha(p.fecha)}</td>
                        <td>{p.servidoSinFacturar > 0 ? `servido ${eur(p.servidoSinFacturar)}` : "sin servir"}</td>
                        <td className="num">{eur(p.servidoSinFacturar + p.sinServir)}</td>
                        <td className="num">—</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </>
      )}
    </>
  );
}

/** Pestaña «Avales»: los avales del cliente y el historial de su límite de riesgo. */
export function PestanaAvales({ riesgo, prefijo }: PropsPestana) {
  const editable = riesgo.puedeGestionar;
  const cambiar = (clave: string, cambio: Partial<FilaAval>) =>
    riesgo.setAvales((lista) => lista.map((a) => (a.clave === clave ? { ...a, ...cambio } : a)));
  const historial = riesgo.datos?.historial ?? [];

  return (
    <>
      {riesgo.avales.length > 0 && (
        <table className="tabla-ficha">
          <thead>
            <tr>
              <th>Entidad</th><th className="num">Importe (€)</th><th>Referencia</th><th>Desde</th><th>Hasta</th><th>Notas</th>
              <th><span className="oculto">Acciones</span></th>
            </tr>
          </thead>
          <tbody>
            {riesgo.avales.map((a, i) => (
              <tr key={a.clave}>
                <td>
                  <input aria-label={`Entidad del aval ${i + 1}`} value={a.entidad} disabled={!editable} maxLength={120} onChange={(e) => cambiar(a.clave, { entidad: e.target.value })} />
                </td>
                <td><input aria-label={`Importe del aval ${i + 1}`} className="num" inputMode="decimal" value={a.importe} disabled={!editable} onChange={(e) => cambiar(a.clave, { importe: e.target.value })} /></td>
                <td><input aria-label={`Referencia del aval ${i + 1}`} className="mono" value={a.referencia} disabled={!editable} maxLength={60} onChange={(e) => cambiar(a.clave, { referencia: e.target.value })} /></td>
                <td><input aria-label={`Inicio del aval ${i + 1}`} type="date" value={a.fechaInicio} disabled={!editable} onChange={(e) => cambiar(a.clave, { fechaInicio: e.target.value })} /></td>
                <td>
                  <input aria-label={`Vencimiento del aval ${i + 1}`} type="date" value={a.fechaVencimiento} disabled={!editable} onChange={(e) => cambiar(a.clave, { fechaVencimiento: e.target.value })} />
                </td>
                <td><input aria-label={`Notas del aval ${i + 1}`} value={a.notas} disabled={!editable} maxLength={500} onChange={(e) => cambiar(a.clave, { notas: e.target.value })} /></td>
                <td className="acciones-fila">
                  {a.vigente === false && <span className="pill warn">No vigente</span>}
                  {editable && (
                    <button type="button" className="btn small ghost" aria-label={`Quitar aval ${i + 1}`}
                      onClick={() => riesgo.setAvales((lista) => lista.filter((x) => x.clave !== a.clave))}>✕</button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <div className="pie-lista">
        {editable && (
          <button type="button" className="btn small secondary" id={`${prefijo}_nuevo_aval`}
            onClick={() => riesgo.setAvales((lista) => [...lista, { clave: nuevaClave(), entidad: "", importe: "", referencia: "", fechaInicio: "", fechaVencimiento: "", notas: "" }])}>
            + Añadir aval
          </button>
        )}
        {riesgo.avales.length === 0 && <span>Sin avales: todo el riesgo queda sin cubrir.</span>}
      </div>

      <h3 className="seccion-ficha">Historial del límite de riesgo</h3>
      {historial.length === 0 ? (
        <p className="vacio-ficha">Sin cambios de límite registrados.</p>
      ) : (
        <div className="tabla-acotada">
          <table className="tabla-ficha">
            <thead>
              <tr><th>Fecha</th><th className="num">Antes</th><th className="num">Después</th><th>Motivo</th><th>Quién</th></tr>
            </thead>
            <tbody>
              {historial.map((h, i) => (
                <tr key={`${h.fecha}-${i}`}>
                  <td>{fecha(h.fecha)}</td>
                  <td className="num">{h.anterior == null ? "Sin límite" : eur(h.anterior)}</td>
                  <td className="num">{h.nuevo == null ? "Sin límite" : eur(h.nuevo)}</td>
                  <td>{h.motivo ?? "—"}</td>
                  <td>{h.usuario ?? "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}
