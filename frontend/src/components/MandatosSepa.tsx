import { useCallback, useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { fecha } from "../lib/format";
import { Campo, ErrorFicha } from "./Ficha";
import { formatearIban, type FilaCuenta } from "./BancosSujeto";

// Mandatos SEPA de un deudor (T4b): son de la empresa activa y del sujeto, y cargan en una de sus cuentas.
// La remesa elige el de cada adeudo y de su uso salen la secuencia (FRST, RCUR, OOFF), la caducidad
// (36 meses sin adeudos) y la modificación del mandato que se comunica al banco.

export type EsquemaMandato = "Core" | "B2B";
export type TipoMandato = "Recurrente" | "Unico";
export type EstadoMandato = "Vigente" | "PendienteFirma" | "SinCuenta" | "Usado" | "Caducado" | "Baja";

export interface ModificacionMandato {
  referenciaAnterior: string | null;
  ibanAnterior: string | null;
  otraEntidad: boolean;
}

/** Un mandato tal como lo devuelve GET /sujetos/{id}/mandatos. */
export interface MandatoSepa {
  id: string;
  sujetoId: string;
  referencia: string;
  esquema: EsquemaMandato;
  tipo: TipoMandato;
  fechaFirma: string | null;
  cuentaId: string | null;
  iban: string | null;
  ibanFormateado: string | null;
  entidad: string | null;
  bic: string | null;
  titular: string | null;
  cuentaActiva: boolean;
  cuentaPredeterminada: boolean;
  fechaBaja: string | null;
  motivoBaja: string | null;
  notas: string | null;
  creadoEn: string;
  adeudos: number;
  ultimoCargo: string | null;
  ultimaReferencia: string | null;
  ultimoIban: string | null;
  estado: EstadoMandato;
  aviso: string | null;
  caducaEl: string | null;
  siguienteSecuencia: string;
  modificacion: ModificacionMandato | null;
  codigoEsquema: string;
  presentado: boolean;
}

/** Mandato en edición (textos para los controles; uno nuevo no tiene id). */
export interface EdicionMandato {
  id?: string;
  /** Referencia con la que está guardado: si no cambia no se vuelve a validar (las antiguas las conoce el banco). */
  referenciaOriginal?: string;
  referencia: string;
  /** Vacío = la predeterminada para cobros. */
  cuentaId: string;
  esquema: EsquemaMandato;
  tipo: TipoMandato;
  fechaFirma: string;
  notas: string;
  presentado: boolean;
}

export const ESTADOS_MANDATO: Record<EstadoMandato, { nombre: string; clase: "ok" | "warn" | "err" }> = {
  Vigente: { nombre: "Vigente", clase: "ok" },
  PendienteFirma: { nombre: "Pendiente de firma", clase: "warn" },
  SinCuenta: { nombre: "Sin cuenta", clase: "err" },
  Usado: { nombre: "Usado", clase: "warn" },
  Caducado: { nombre: "Caducado", clase: "err" },
  Baja: { nombre: "De baja", clase: "warn" },
};

export const ESQUEMAS: Record<EsquemaMandato, string> = {
  Core: "CORE · básico (particulares y empresas)",
  B2B: "B2B · entre empresas, sin devolución",
};

export const TIPOS: Record<TipoMandato, string> = { Recurrente: "Recurrente", Unico: "Pago único" };

const hoy = () => new Date().toISOString().slice(0, 10);
const t = (v: string) => (v.trim() === "" ? null : v.trim());
const sinEspacios = (v: string) => v.replace(/\s/g, "");

export const edicionNueva = (): EdicionMandato => ({ referencia: "", cuentaId: "", esquema: "Core", tipo: "Recurrente", fechaFirma: "", notas: "", presentado: false });

export function edicionDesde(m: MandatoSepa): EdicionMandato {
  return {
    id: m.id, referenciaOriginal: m.referencia, referencia: m.referencia, cuentaId: m.cuentaId ?? "", esquema: m.esquema, tipo: m.tipo,
    fechaFirma: m.fechaFirma ?? "", notas: m.notas ?? "", presentado: m.presentado,
  };
}

/** Cuerpo de POST /sujetos/{id}/mandatos y PUT /sujetos/mandatos/{id}. */
export function cuerpoMandato(e: EdicionMandato) {
  return { referencia: t(e.referencia), cuentaId: e.cuentaId || null, esquema: e.esquema, tipo: e.tipo, fechaFirma: e.fechaFirma || null, notas: t(e.notas) };
}

/** Errores que se ven sin ir al servidor. */
export function revisarMandato(e: EdicionMandato, dia: string): string | null {
  const r = sinEspacios(e.referencia);
  if (e.id && r === "") return "Escribe la referencia del mandato.";
  if (r !== "" && r !== e.referenciaOriginal) {
    if (r.length > 35) return `La referencia del mandato admite hasta 35 caracteres (tiene ${r.length}).`;
    if (!/^[A-Za-z0-9/\-?:().,'+]+$/.test(r)) return "La referencia del mandato solo admite letras sin acentos ni eñes, números y / - ? : ( ) . , ' +";
    if (r.startsWith("/") || r.endsWith("/") || r.includes("//")) return "La referencia del mandato no puede empezar ni acabar por «/» ni llevar «//».";
  }
  if (e.fechaFirma && e.fechaFirma > dia) return "La fecha de firma del mandato no puede ser posterior a hoy.";
  return null;
}

/** Qué comunicará al banco el próximo adeudo de un mandato ya presentado que cambió de referencia o de cuenta. */
export function textoModificacion(m: MandatoSepa): string | null {
  const mod = m.modificacion;
  if (!mod) return null;
  if (mod.otraEntidad) return "Su cuenta es ahora de otro banco: el próximo adeudo irá como primero (FRST) e indicará al banco el cambio de entidad.";
  const partes = [
    mod.referenciaAnterior ? `la referencia anterior (${mod.referenciaAnterior})` : null,
    mod.ibanAnterior ? `la cuenta anterior (${formatearIban(mod.ibanAnterior)})` : null,
  ].filter(Boolean);
  return `El próximo adeudo comunicará al banco ${partes.join(" y ")}.`;
}

function descargarBlob(blob: Blob, nombre: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = nombre;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

/**
 * Estado de los mandatos de la ficha abierta: carga los del sujeto en la empresa activa y edita uno a la
 * vez. El mandato en edición se guarda con su botón o, si se tocó, al guardar la ficha (en un alta, cuando
 * ya existe el cliente). Baja, reactivación, eliminación e impreso actúan al momento.
 */
export function useMandatosSepa(sujetoId: string | null | undefined, apertura: number) {
  const [lista, setLista] = useState<MandatoSepa[]>([]);
  const [edicion, setEdicion] = useState<EdicionMandato | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [fallo, setFallo] = useState<string | null>(null);
  const tocado = useRef(false);
  const actual = useRef(edicion);
  actual.current = edicion;

  useEffect(() => {
    tocado.current = false;
    setEdicion(null);
    setFallo(null);
  }, [apertura]);

  const recargar = useCallback(async (destino: string | null | undefined) => {
    if (!destino) {
      setLista([]);
      return;
    }
    try {
      setLista((await api.get<MandatoSepa[]>(`/sujetos/${destino}/mandatos`)) ?? []);
      setError(null);
    } catch {
      setError("No se han podido cargar los mandatos SEPA de este tercero.");
    }
  }, []);

  useEffect(() => {
    let vigente = true;
    setError(null);
    if (!sujetoId) {
      setLista([]);
      return;
    }
    api
      .get<MandatoSepa[]>(`/sujetos/${sujetoId}/mandatos`)
      .then((l) => {
        if (vigente) setLista(l ?? []);
      })
      .catch(() => {
        if (vigente) setError("No se han podido cargar los mandatos SEPA de este tercero.");
      });
    return () => {
      vigente = false;
    };
  }, [sujetoId, apertura]);

  const editar = useCallback((cambio: Partial<EdicionMandato>) => {
    tocado.current = true;
    setEdicion((e) => (e ? { ...e, ...cambio } : e));
  }, []);

  const nuevo = useCallback(() => {
    tocado.current = true;
    setFallo(null);
    setEdicion(edicionNueva());
  }, []);

  const abrir = useCallback((m: MandatoSepa) => {
    tocado.current = false;
    setFallo(null);
    setEdicion(edicionDesde(m));
  }, []);

  const cerrar = useCallback(() => {
    tocado.current = false;
    setFallo(null);
    setEdicion(null);
  }, []);

  /** Guarda el mandato en edición en el sujeto <paramref name="destino"/>. Lanza el error si falla. */
  const guardarEdicion = useCallback(
    async (destino: string | null | undefined) => {
      const e = actual.current;
      if (!e || !destino) return;
      const problema = revisarMandato(e, hoy());
      if (problema) throw new Error(problema);
      if (e.id) await api.put<MandatoSepa>(`/sujetos/mandatos/${e.id}`, cuerpoMandato(e));
      else await api.post<MandatoSepa>(`/sujetos/${destino}/mandatos`, cuerpoMandato(e));
      tocado.current = false;
      setEdicion(null);
      setFallo(null);
      await recargar(destino);
    },
    [recargar],
  );

  /** Botón «Guardar mandato»: el error se queda en el editor. */
  const guardarAhora = useCallback(async () => {
    setFallo(null);
    try {
      await guardarEdicion(sujetoId);
    } catch (e) {
      setFallo(e instanceof Error ? e.message : "No se pudo guardar el mandato.");
    }
  }, [guardarEdicion, sujetoId]);

  /** Al guardar la ficha: guarda el mandato en edición si se tocó. */
  const guardar = useCallback(
    async (destino: string | null | undefined) => {
      if (!tocado.current || !actual.current) return;
      await guardarEdicion(destino);
    },
    [guardarEdicion],
  );

  /** Errores que se ven sin ir al servidor (para no guardar la ficha a medias). */
  const revisar = useCallback(() => {
    const e = actual.current;
    if (!e || !tocado.current) return null;
    const problema = revisarMandato(e, hoy());
    return problema ? { mensaje: problema, pestana: "bancos" } : null;
  }, []);

  const accion = useCallback(
    async (hacer: () => Promise<unknown>, recarga = true) => {
      setFallo(null);
      try {
        await hacer();
        if (recarga) await recargar(sujetoId);
      } catch (e) {
        setFallo(e instanceof Error ? e.message : "No se pudo completar la acción.");
      }
    },
    [recargar, sujetoId],
  );

  const darDeBaja = useCallback(
    (m: MandatoSepa, motivo: string) =>
      accion(async () => {
        await api.post(`/sujetos/mandatos/${m.id}/baja`, { motivo: t(motivo) });
        if (actual.current?.id === m.id) cerrar();
      }),
    [accion, cerrar],
  );
  const reactivar = useCallback((m: MandatoSepa) => accion(() => api.post(`/sujetos/mandatos/${m.id}/reactivar`)), [accion]);
  const eliminar = useCallback(
    (m: MandatoSepa) =>
      accion(async () => {
        await api.del(`/sujetos/mandatos/${m.id}`);
        if (actual.current?.id === m.id) cerrar();
      }),
    [accion, cerrar],
  );
  const imprimir = useCallback(
    (m: MandatoSepa) =>
      accion(async () => {
        descargarBlob(await api.archivo(`/sujetos/mandatos/${m.id}/pdf`), `mandato-sepa-${m.referencia}.pdf`);
      }, false),
    [accion],
  );

  return { lista, edicion, editar, nuevo, abrir, cerrar, guardarAhora, guardar, revisar, darDeBaja, reactivar, eliminar, imprimir, error, fallo, tocado: () => tocado.current };
}

export type MandatosFicha = ReturnType<typeof useMandatosSepa>;

/** Guarda el mandato en edición al guardar la ficha; si falla, el error lleva a la pestaña Bancos. */
export async function guardarMandatoDeFicha(mandatos: MandatosFicha, sujeto: string | null | undefined, alta?: { que: string; alFallar: () => void }) {
  try {
    await mandatos.guardar(sujeto);
  } catch (e) {
    const mensaje = e instanceof Error ? e.message : "No se pudo guardar el mandato SEPA.";
    alta?.alFallar();
    throw new ErrorFicha(alta ? `${alta.que} dado de alta, pero falta corregir su mandato SEPA: ${mensaje}` : mensaje, "bancos");
  }
}

interface Props {
  mandatos: MandatosFicha;
  prefijo: string;
  /** Cuentas del tercero (las guardadas tienen id y se pueden elegir). */
  cuentas: FilaCuenta[];
  /** Ficha aún sin guardar: el mandato nuevo se da de alta al guardar la ficha. */
  alta: boolean;
}

/** Mandatos SEPA del tercero en la empresa activa: lista y, debajo, el que se está editando. */
export function SeccionMandatos({ mandatos, prefijo, cuentas, alta }: Props) {
  const { lista, edicion, editar, nuevo, abrir, cerrar, guardarAhora, darDeBaja, reactivar, eliminar, imprimir, fallo } = mandatos;
  const [bajando, setBajando] = useState(false);
  const [motivoBaja, setMotivoBaja] = useState("");
  const abierto = edicion?.id ? lista.find((m) => m.id === edicion.id) : undefined;
  const guardadas = cuentas.filter((c) => c.id && (c.activa || c.id === edicion?.cuentaId));
  const huerfana = edicion?.cuentaId && !guardadas.some((c) => c.id === edicion.cuentaId) ? abierto : undefined;
  const modificacion = abierto ? textoModificacion(abierto) : null;
  const id = (campo: string) => `${prefijo}_md_${campo}`;

  useEffect(() => {
    setBajando(false);
    setMotivoBaja("");
  }, [edicion?.id]);

  const confirmarEliminar = (m: MandatoSepa) => {
    if (window.confirm(`¿Eliminar el mandato ${m.referencia}? Nunca se ha presentado al banco.`)) eliminar(m);
  };

  return (
    <>
      <h3 className="seccion-ficha">Mandatos SEPA de domiciliación</h3>
      {mandatos.error && <p className="aviso error" role="alert">{mandatos.error}</p>}
      {lista.length > 0 ? (
        <table className="tabla-ficha">
          <thead>
            <tr>
              <th>Referencia</th><th>Esquema</th><th>Cuenta de cargo</th><th>Firma</th><th>Adeudos</th><th>Estado</th>
              <th><span className="oculto">Acciones</span></th>
            </tr>
          </thead>
          <tbody>
            {lista.map((m) => {
              const estado = ESTADOS_MANDATO[m.estado];
              const activo = m.id === edicion?.id;
              return (
                <tr key={m.id} aria-selected={activo} className={activo ? "fila-activa" : undefined}>
                  <td><span className="mono" style={{ whiteSpace: "nowrap" }}>{m.referencia}</span></td>
                  <td>{m.codigoEsquema}{m.tipo === "Unico" && " · pago único"}</td>
                  <td><span className="mono">{m.ibanFormateado ?? "—"}</span></td>
                  <td>{m.fechaFirma ? fecha(m.fechaFirma) : "—"}</td>
                  <td>{m.adeudos > 0 ? `${m.adeudos} · último ${fecha(m.ultimoCargo)}` : "Ninguno"}</td>
                  <td>
                    <span className={`pill ${estado.clase}`} title={m.aviso ?? undefined}>{estado.nombre}</span>
                    {m.estado === "Vigente" && <span className="pill">Próximo {m.siguienteSecuencia}</span>}
                  </td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small secondary" onClick={() => (activo ? cerrar() : abrir(m))}>{activo ? "Cerrar" : "Editar"}</button>
                    <button type="button" className="btn small ghost" aria-label={`Imprimir el mandato ${m.referencia}`} onClick={() => imprimir(m)}>Imprimir</button>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      ) : (
        !edicion && <p className="vacio-ficha">Sin mandatos en esta empresa: sus recibos no se pueden remesar por SEPA.</p>
      )}

      {fallo && !edicion && <p className="aviso error" role="alert">{fallo}</p>}

      {edicion && (
        <fieldset className="editor-elemento">
          <legend>{edicion.id ? `Mandato ${edicion.referenciaOriginal}` : "Nuevo mandato SEPA"}</legend>
          {abierto?.aviso && <p className="aviso">{abierto.aviso.charAt(0).toUpperCase() + abierto.aviso.slice(1)}</p>}
          {modificacion && <p className="aviso">{modificacion}</p>}
          <div className="rejilla">
            <Campo etiqueta={edicion.id ? "Referencia (UMR)" : "Referencia (vacía: NIF y número)"} id={id("ref")} ancho={2}>
              <input id={id("ref")} className="mono" maxLength={40} value={edicion.referencia} onChange={(e) => editar({ referencia: e.target.value })} />
            </Campo>
            <Campo etiqueta="Cuenta de cargo" id={id("cuenta")} ancho={4}>
              <select id={id("cuenta")} value={edicion.cuentaId} onChange={(e) => editar({ cuentaId: e.target.value })}>
                {(!edicion.id || !edicion.cuentaId) && <option value="">La predeterminada para cobros</option>}
                {guardadas.map((c) => (
                  <option key={c.id} value={c.id}>
                    {formatearIban(c.iban)}{c.entidad ? ` · ${c.entidad}` : ""}{c.activa ? "" : " (de baja)"}
                  </option>
                ))}
                {huerfana && <option value={edicion.cuentaId}>{huerfana.ibanFormateado ?? "Cuenta eliminada"} (ya no está en sus cuentas)</option>}
              </select>
            </Campo>
            <Campo etiqueta="Esquema" id={id("esquema")} ancho={3}>
              <select id={id("esquema")} value={edicion.esquema} disabled={edicion.presentado} onChange={(e) => editar({ esquema: e.target.value as EsquemaMandato })}>
                {(Object.keys(ESQUEMAS) as EsquemaMandato[]).map((k) => (<option key={k} value={k}>{ESQUEMAS[k]}</option>))}
              </select>
            </Campo>
            <Campo etiqueta="Tipo de pago" id={id("tipo")} ancho={1}>
              <select id={id("tipo")} value={edicion.tipo} disabled={edicion.presentado} onChange={(e) => editar({ tipo: e.target.value as TipoMandato })}>
                {(Object.keys(TIPOS) as TipoMandato[]).map((k) => (<option key={k} value={k}>{TIPOS[k]}</option>))}
              </select>
            </Campo>
            <Campo etiqueta="Fecha de firma" id={id("firma")} ancho={2}>
              <input id={id("firma")} type="date" max={hoy()} value={edicion.fechaFirma} onChange={(e) => editar({ fechaFirma: e.target.value })} />
            </Campo>
            <Campo etiqueta="Notas" id={id("notas")} ancho={6}>
              <input id={id("notas")} maxLength={500} value={edicion.notas} onChange={(e) => editar({ notas: e.target.value })} />
            </Campo>
            {bajando && abierto && (
              <Campo etiqueta="Motivo de la baja" id={id("motivo")} ancho={4}>
                <input id={id("motivo")} maxLength={200} autoFocus value={motivoBaja} onChange={(e) => setMotivoBaja(e.target.value)} />
              </Campo>
            )}
          </div>
          {edicion.presentado && <p className="aviso">Ya se ha presentado al banco: para cambiar de esquema o de tipo, dalo de baja y firma uno nuevo.</p>}
          {alta && !edicion.id && <p className="aviso">Se dará de alta al guardar el cliente, en la cuenta elegida.</p>}
          {fallo && <p className="aviso error" role="alert">{fallo}</p>}
          <div className="pie-lista">
            {bajando && abierto ? (
              <>
                <button type="button" className="btn small" onClick={() => darDeBaja(abierto, motivoBaja)}>Confirmar baja</button>
                <button type="button" className="btn small secondary" onClick={() => setBajando(false)}>No darlo de baja</button>
              </>
            ) : (
              <>
                {!alta && <button type="button" className="btn small" onClick={guardarAhora}>{edicion.id ? "Guardar mandato" : "Dar de alta el mandato"}</button>}
                <button type="button" className="btn small secondary" onClick={cerrar}>{alta && !edicion.id ? "Quitar" : "Cancelar"}</button>
                {abierto && !abierto.fechaBaja && <button type="button" className="btn small secondary" onClick={() => setBajando(true)}>Dar de baja</button>}
                {abierto?.fechaBaja && <button type="button" className="btn small secondary" onClick={() => reactivar(abierto)}>Reactivar</button>}
                {abierto && !abierto.presentado && <button type="button" className="btn small ghost" onClick={() => confirmarEliminar(abierto)}>Eliminar</button>}
              </>
            )}
          </div>
        </fieldset>
      )}

      {!edicion && (
        <div className="pie-lista">
          <button type="button" className="btn small secondary" onClick={nuevo}>+ Nuevo mandato</button>
        </div>
      )}
    </>
  );
}
