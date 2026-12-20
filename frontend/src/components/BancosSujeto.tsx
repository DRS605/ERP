import { useCallback, useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha } from "./Ficha";
import type { RolSujeto } from "./IdentidadFiscal";
import { AvisoCompartido } from "./ContactoSujeto";

// Bancos de un tercero (T4a): las cuentas son del sujeto y las comparten todas sus fichas del mismo NIF.
// Una de las activas es la predeterminada para cobrarle (domiciliar sus recibos) y otra —o la misma—
// para pagarle (transferencias y confirming). El IBAN se comprueba al escribirlo y propone banco y BIC.

export type UsoCuenta = "cobros" | "pagos";

/** Una cuenta tal como la devuelve GET/PUT /sujetos/{id}/bancos. */
export interface CuentaBancaria {
  id: string;
  iban: string;
  ibanFormateado: string;
  bic: string | null;
  entidad: string | null;
  titular: string | null;
  predeterminadaCobros: boolean;
  predeterminadaPagos: boolean;
  activa: boolean;
  notas: string | null;
  esSepa: boolean;
  ibanValido: boolean;
}

export interface BancosSujeto {
  sujetoId: string;
  cuentas: CuentaBancaria[];
  fichas: RolSujeto[];
}

/** Respuesta de GET /comprobar-iban. */
export interface ComprobacionIban {
  valido: boolean;
  iban: string | null;
  formateado: string | null;
  pais: string | null;
  esSepa: boolean;
  entidad: string | null;
  bic: string | null;
  error: string | null;
}

/** Cuenta en edición (textos para los controles; las nuevas no tienen id). */
export interface FilaCuenta {
  clave: string;
  id?: string;
  iban: string;
  entidad: string;
  bic: string;
  titular: string;
  notas: string;
  predeterminadaCobros: boolean;
  predeterminadaPagos: boolean;
  activa: boolean;
  /** Lo que dijo la comprobación del IBAN escrito (null = aún no comprobado o no tocado). */
  comprobacion: ComprobacionIban | null;
  /** Entidad y BIC que puso la comprobación: si se cambia el IBAN se sustituyen; si se escribieron a mano, no. */
  propuestos: { entidad: string; bic: string } | null;
}

let contador = 0;
const nuevaClave = () => `cb${++contador}`;
const s = (v: string | null | undefined) => v ?? "";
const t = (v: string) => (v.trim() === "" ? null : v.trim());
/** IBAN sin espacios, guiones ni puntos y en mayúsculas (como lo guarda el servidor). */
export const normalizarIban = (v: string) => v.replace(/[\s.-]/g, "").toUpperCase().replace(/^IBAN(?=[A-Z])/, "");
/** IBAN en grupos de cuatro. */
export const formatearIban = (v: string) => normalizarIban(v).replace(/(.{4})(?=.)/g, "$1 ");

export function filaDesde(c: CuentaBancaria): FilaCuenta {
  return {
    clave: c.id, id: c.id, iban: c.ibanFormateado || c.iban, entidad: s(c.entidad), bic: s(c.bic), titular: s(c.titular), notas: s(c.notas),
    predeterminadaCobros: c.predeterminadaCobros, predeterminadaPagos: c.predeterminadaPagos, activa: c.activa,
    comprobacion: c.ibanValido ? null : { valido: false, iban: c.iban, formateado: null, pais: null, esSepa: false, entidad: null, bic: null, error: "Este IBAN no es válido: corrígelo." },
    propuestos: null,
  };
}

export const filasDesde = (b: BancosSujeto | null | undefined): FilaCuenta[] => (b?.cuentas ?? []).map(filaDesde);

/** Cuerpo de PUT /sujetos/{id}/bancos: la lista es el estado final (con id se modifica, sin id se crea). */
export function cuerpoBancos(filas: FilaCuenta[]) {
  return {
    cuentas: filas.map((f) => ({
      id: f.id ?? null, iban: normalizarIban(f.iban), bic: t(f.bic), entidad: t(f.entidad), titular: t(f.titular), notas: t(f.notas),
      predeterminadaCobros: f.activa && f.predeterminadaCobros, predeterminadaPagos: f.activa && f.predeterminadaPagos, activa: f.activa,
    })),
  };
}

/** IBAN que irá en la ficha al darla de alta: el de la cuenta predeterminada para ese uso o, si no hay, el de la primera activa. */
export function ibanPredeterminado(filas: FilaCuenta[], uso: UsoCuenta): string | null {
  const activas = filas.filter((f) => f.activa && f.iban.trim() !== "");
  const f = activas.find((x) => (uso === "cobros" ? x.predeterminadaCobros : x.predeterminadaPagos)) ?? activas[0];
  return f ? normalizarIban(f.iban) : null;
}

/**
 * Junta las cuentas que ya tiene un sujeto con las escritas en la ficha sin saber que eran suyas (alta con
 * un NIF que ya existía, o la cuenta que el alta acaba de crear con su IBAN): ninguna de las suyas se
 * pierde, una escrita con un IBAN que ya tenía completa esa cuenta en vez de repetirla, y las marcas de
 * predeterminada escritas en la ficha mandan sobre las que tenía.
 */
export function fusionarBancos(existente: FilaCuenta[], local: FilaCuenta[]): FilaCuenta[] {
  const escritas = local.filter((f) => !f.id && f.iban.trim() !== "");
  const porIban = new Map(escritas.map((f) => [normalizarIban(f.iban), f]));
  const usadas = new Set<string>();
  const elegida = (uso: "predeterminadaCobros" | "predeterminadaPagos") => escritas.some((f) => f.activa && f[uso]);
  const cobros = elegida("predeterminadaCobros");
  const pagos = elegida("predeterminadaPagos");
  const suyas = existente.map((e) => {
    const l = porIban.get(normalizarIban(e.iban));
    if (!l) return { ...e, predeterminadaCobros: e.predeterminadaCobros && !cobros, predeterminadaPagos: e.predeterminadaPagos && !pagos };
    usadas.add(l.clave);
    return {
      ...e,
      entidad: l.entidad.trim() || e.entidad,
      bic: l.bic.trim() || e.bic,
      titular: l.titular.trim() || e.titular,
      notas: l.notas.trim() || e.notas,
      activa: l.activa,
      predeterminadaCobros: cobros ? l.predeterminadaCobros : e.predeterminadaCobros,
      predeterminadaPagos: pagos ? l.predeterminadaPagos : e.predeterminadaPagos,
    };
  });
  return [...suyas, ...escritas.filter((f) => !usadas.has(f.clave))];
}

/** Errores que se ven sin ir al servidor (el IBAN se comprueba al salir del campo). */
export function revisarBancos(filas: FilaCuenta[]): { mensaje: string; clave: string } | null {
  const vacia = filas.find((f) => f.iban.trim() === "");
  if (vacia) return { mensaje: "Cuenta bancaria: escribe el IBAN o quita la cuenta.", clave: vacia.clave };
  const mala = filas.find((f) => f.comprobacion && !f.comprobacion.valido);
  if (mala) return { mensaje: mala.comprobacion?.error ?? `El IBAN ${formatearIban(mala.iban)} no es válido.`, clave: mala.clave };
  const vistas = new Set<string>();
  for (const f of filas) {
    const n = normalizarIban(f.iban);
    if (vistas.has(n)) return { mensaje: `La cuenta ${formatearIban(n)} está repetida.`, clave: f.clave };
    vistas.add(n);
  }
  return null;
}

/** Cuenta a la que se refiere un error del servidor («Cuenta ES91 …:», «La cuenta ES91 … está…», «El IBAN «…»…»). */
export function cuentaDelError(filas: FilaCuenta[], mensaje: string): string | null {
  const candidatos = [...mensaje.matchAll(/([A-Z]{2}\d{2}(?:\s?[A-Z0-9]{1,4}){2,8})/g)].map((m) => normalizarIban(m[1]));
  return filas.find((f) => candidatos.includes(normalizarIban(f.iban)))?.clave ?? null;
}

/** Marca una cuenta como predeterminada para un uso y quita la marca a las demás (solo una por uso). */
export function marcarPredeterminada(filas: FilaCuenta[], clave: string, uso: UsoCuenta, valor: boolean): FilaCuenta[] {
  const campo = uso === "cobros" ? "predeterminadaCobros" : "predeterminadaPagos";
  return filas.map((f) => (f.clave === clave ? { ...f, [campo]: valor } : valor ? { ...f, [campo]: false } : f));
}

/** Aplica el resultado de comprobar el IBAN: banco y BIC propuestos si están vacíos o los puso otra comprobación. */
export function aplicarComprobacion(f: FilaCuenta, c: ComprobacionIban): FilaCuenta {
  if (!c.valido) return { ...f, comprobacion: c };
  const sustituible = (actual: string, propuesto: string | undefined) => actual.trim() === "" || actual === propuesto;
  const entidad = sustituible(f.entidad, f.propuestos?.entidad) ? s(c.entidad) : f.entidad;
  const bic = sustituible(f.bic, f.propuestos?.bic) ? s(c.bic) : f.bic;
  return { ...f, iban: c.formateado ?? f.iban, entidad, bic, comprobacion: c, propuestos: { entidad: s(c.entidad), bic: s(c.bic) } };
}

/**
 * Estado de la pestaña Bancos de la ficha abierta: carga las cuentas del sujeto (el de la ficha o, en un
 * alta, el que ya tiene ese NIF) y las guarda de una vez. <paramref name="apertura"/> cambia cada vez
 * que se abre una ficha, para recargar aunque sea la misma.
 */
export function useBancosSujeto(sujetoId: string | null | undefined, apertura: number) {
  const [filas, setFilas] = useState<FilaCuenta[]>([]);
  const [fichas, setFichas] = useState<RolSujeto[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [abierta, abrir] = useState<string | null>(null);
  const tocado = useRef(false);
  const origen = useRef<string | null>(null);
  const actual = useRef(filas);
  actual.current = filas;

  useEffect(() => {
    tocado.current = false;
    setFilas([]);
    abrir(null);
  }, [apertura]);

  useEffect(() => {
    let vigente = true;
    setError(null);
    if (!sujetoId) {
      origen.current = null;
      setFichas([]);
      if (!tocado.current) setFilas([]);
      return;
    }
    api
      .get<BancosSujeto>(`/sujetos/${sujetoId}/bancos`)
      .then((b) => {
        if (!vigente || !b) return;
        const cargadas = filasDesde(b);
        origen.current = sujetoId;
        setFichas(b.fichas ?? []);
        setFilas((f) => (tocado.current ? fusionarBancos(cargadas, f) : cargadas));
      })
      .catch(() => {
        if (vigente) setError("No se han podido cargar las cuentas bancarias de este tercero.");
      });
    return () => {
      vigente = false;
    };
  }, [sujetoId, apertura]);

  const cambiar = useCallback((f: (filas: FilaCuenta[]) => FilaCuenta[]) => {
    tocado.current = true;
    setFilas(f);
  }, []);

  /** Comprueba el IBAN de una cuenta (al salir del campo) y propone su banco y BIC. */
  const comprobar = useCallback(async (clave: string) => {
    const fila = actual.current.find((f) => f.clave === clave);
    if (!fila || fila.iban.trim() === "") return;
    try {
      const c = await api.get<ComprobacionIban>(`/comprobar-iban?iban=${encodeURIComponent(fila.iban)}`);
      if (!c) return;
      setFilas((fs) => fs.map((f) => (f.clave === clave && normalizarIban(f.iban) === normalizarIban(fila.iban) ? aplicarComprobacion(f, c) : f)));
    } catch {
      // Sin comprobación previa: el servidor la hará al guardar.
    }
  }, []);

  /** Errores que se ven sin ir al servidor; abre la cuenta que falla. */
  const revisar = useCallback(() => {
    const fallo = revisarBancos(actual.current);
    if (fallo) abrir(fallo.clave);
    return fallo ? { mensaje: fallo.mensaje, pestana: "bancos" } : null;
  }, []);

  /** Guarda las cuentas en el sujeto en el que ha quedado la ficha (si se ha tocado algo). */
  const guardar = useCallback(async (destino: string | null | undefined) => {
    if (!tocado.current || !destino) return;
    let enviar = actual.current;
    if (destino !== origen.current) {
      const existente = await api.get<BancosSujeto>(`/sujetos/${destino}/bancos`);
      enviar = fusionarBancos(filasDesde(existente), enviar);
    }
    let guardado: BancosSujeto | undefined;
    try {
      guardado = await api.put<BancosSujeto>(`/sujetos/${destino}/bancos`, cuerpoBancos(enviar));
    } catch (e) {
      if (e instanceof Error) abrir(cuentaDelError(actual.current, e.message));
      throw e;
    }
    tocado.current = false;
    origen.current = destino;
    if (guardado) {
      setFilas(filasDesde(guardado));
      setFichas(guardado.fichas ?? []);
      abrir(null);
    }
  }, []);

  return { filas, cambiar, fichas, error, comprobar, revisar, guardar, abierta, abrir, tocado: () => tocado.current };
}

export type BancosFicha = ReturnType<typeof useBancosSujeto>;

/**
 * Guarda las cuentas al guardar una ficha. Si falla, el error lleva a la pestaña Bancos; si la ficha se
 * acaba de dar de alta, <paramref name="alta"/> la deja abierta como existente para corregir y volver a guardar.
 */
export async function guardarBancosDeFicha(bancos: BancosFicha, sujeto: string | null | undefined, alta?: { que: string; alFallar: () => void }) {
  try {
    await bancos.guardar(sujeto);
  } catch (e) {
    const mensaje = e instanceof Error ? e.message : "No se pudieron guardar las cuentas bancarias.";
    alta?.alFallar();
    throw new ErrorFicha(alta ? `${alta.que} dado de alta, pero falta corregir sus cuentas: ${mensaje}` : mensaje, "bancos");
  }
}

const USOS: Record<UsoCuenta, { pill: string; casilla: string }> = {
  cobros: { pill: "Cobros", casilla: "Predeterminada para cobrarle (domiciliar sus recibos)" },
  pagos: { pill: "Pagos", casilla: "Predeterminada para pagarle (transferencias y confirming)" },
};

interface Props {
  bancos: BancosFicha;
  prefijo: string;
  idFicha?: string;
  /** Uso principal de la ficha: cobros (cliente) o pagos (proveedor, agricultor). Se marca en la primera cuenta. */
  uso: UsoCuenta;
  /** Qué pasa si no tiene cuentas. */
  sinCuentas: string;
}

/** Cuentas del tercero: lista y, debajo, la que se está editando. */
export function PestanaBancos({ bancos, prefijo, idFicha, uso, sinCuentas }: Props) {
  const { filas, cambiar, abierta, abrir, comprobar } = bancos;
  const cuenta = filas.find((f) => f.clave === abierta);
  const editar = (cambio: Partial<FilaCuenta>) => cambiar((fs) => fs.map((f) => (f.clave === abierta ? { ...f, ...cambio } : f)));
  const predeterminada = (u: UsoCuenta, valor: boolean) => abierta && cambiar((fs) => marcarPredeterminada(fs, abierta, u, valor));
  const anadir = () => {
    const clave = nuevaClave();
    cambiar((fs) => {
      const sinCobros = !fs.some((f) => f.activa && f.predeterminadaCobros);
      const sinPagos = !fs.some((f) => f.activa && f.predeterminadaPagos);
      return [
        ...fs,
        {
          clave, iban: "", entidad: "", bic: "", titular: "", notas: "", activa: true, comprobacion: null, propuestos: null,
          predeterminadaCobros: sinCobros && (uso === "cobros" || fs.length === 0),
          predeterminadaPagos: sinPagos && (uso === "pagos" || fs.length === 0),
        },
      ];
    });
    abrir(clave);
  };
  const quitar = (clave: string) => {
    cambiar((fs) => fs.filter((f) => f.clave !== clave));
    if (abierta === clave) abrir(null);
  };
  const errorIban = cuenta?.comprobacion && !cuenta.comprobacion.valido ? cuenta.comprobacion.error ?? "El IBAN no es válido." : undefined;

  return (
    <>
      {bancos.error && <p className="aviso error" role="alert">{bancos.error}</p>}
      {filas.length > 0 ? (
        <table className="tabla-ficha">
          <thead>
            <tr><th>IBAN</th><th>Banco</th><th>BIC</th><th>Titular</th><th>Uso</th><th><span className="oculto">Acciones</span></th></tr>
          </thead>
          <tbody>
            {filas.map((f) => (
              <tr key={f.clave} aria-selected={f.clave === abierta} className={f.clave === abierta ? "fila-activa" : undefined}>
                <td>
                  <span className="mono">{f.iban ? formatearIban(f.iban) : "Sin IBAN"}</span>
                  {f.comprobacion && !f.comprobacion.valido && <span className="pill err">IBAN erróneo</span>}
                </td>
                <td>{f.entidad || "—"}</td>
                <td><span className="mono">{f.bic || "—"}</span></td>
                <td>{f.titular || "—"}</td>
                <td>
                  {!f.activa && <span className="pill warn">De baja</span>}
                  {f.activa && f.predeterminadaCobros && <span className="pill ok">{USOS.cobros.pill}</span>}
                  {f.activa && f.predeterminadaPagos && <span className="pill ok">{USOS.pagos.pill}</span>}
                  {f.activa && !f.predeterminadaCobros && !f.predeterminadaPagos && "—"}
                </td>
                <td className="acciones-fila">
                  <button type="button" className="btn small secondary" onClick={() => abrir(f.clave === abierta ? null : f.clave)}>
                    {f.clave === abierta ? "Cerrar" : "Editar"}
                  </button>
                  <button type="button" className="btn small ghost" aria-label={`Quitar la cuenta ${f.iban ? formatearIban(f.iban) : "sin IBAN"}`} onClick={() => quitar(f.clave)}>✕</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <p className="vacio-ficha">{sinCuentas}</p>
      )}

      {cuenta && (
        <fieldset className="editor-elemento">
          <legend>{cuenta.id ? `Editando la cuenta ${formatearIban(cuenta.iban)}` : "Nueva cuenta bancaria"}</legend>
          <div className="rejilla">
            <Campo etiqueta="IBAN" id={`${prefijo}_cb_iban`} ancho={4} error={errorIban}>
              <input
                id={`${prefijo}_cb_iban`}
                className="mono"
                value={cuenta.iban}
                autoFocus={!cuenta.id}
                aria-invalid={errorIban ? true : undefined}
                aria-describedby={errorIban ? `${prefijo}_cb_iban-error` : undefined}
                onChange={(e) => editar({ iban: e.target.value.toUpperCase(), comprobacion: null })}
                onBlur={() => comprobar(cuenta.clave)}
              />
            </Campo>
            <Campo etiqueta="BIC / SWIFT" id={`${prefijo}_cb_bic`}>
              <input id={`${prefijo}_cb_bic`} className="mono" maxLength={11} value={cuenta.bic} onChange={(e) => editar({ bic: e.target.value.toUpperCase() })} />
            </Campo>
            <Campo etiqueta="Banco" id={`${prefijo}_cb_entidad`} ancho={3}>
              <input id={`${prefijo}_cb_entidad`} maxLength={100} value={cuenta.entidad} onChange={(e) => editar({ entidad: e.target.value })} />
            </Campo>
            <Campo etiqueta="Titular (si no es el propio tercero)" id={`${prefijo}_cb_titular`} ancho={3}>
              <input id={`${prefijo}_cb_titular`} maxLength={150} value={cuenta.titular} onChange={(e) => editar({ titular: e.target.value })} />
            </Campo>
            <Campo etiqueta="Notas" id={`${prefijo}_cb_notas`} ancho={6}>
              <input id={`${prefijo}_cb_notas`} maxLength={500} value={cuenta.notas} onChange={(e) => editar({ notas: e.target.value })} />
            </Campo>
            {(["cobros", "pagos"] as UsoCuenta[]).map((u) => (
              <div className="campo campo-casilla ancho-3" key={u}>
                <label className="casilla" htmlFor={`${prefijo}_cb_${u}`}>
                  <input
                    id={`${prefijo}_cb_${u}`}
                    type="checkbox"
                    disabled={!cuenta.activa}
                    checked={cuenta.activa && (u === "cobros" ? cuenta.predeterminadaCobros : cuenta.predeterminadaPagos)}
                    onChange={(e) => predeterminada(u, e.target.checked)}
                  />
                  {USOS[u].casilla}
                </label>
              </div>
            ))}
            <div className="campo campo-casilla">
              <label className="casilla" htmlFor={`${prefijo}_cb_activa`}>
                <input
                  id={`${prefijo}_cb_activa`}
                  type="checkbox"
                  checked={cuenta.activa}
                  onChange={(e) => editar(e.target.checked ? { activa: true } : { activa: false, predeterminadaCobros: false, predeterminadaPagos: false })}
                />
                Activa
              </label>
            </div>
          </div>
        </fieldset>
      )}

      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={anadir}>+ Añadir cuenta</button>
      </div>
      <AvisoCompartido fichas={bancos.fichas} idFicha={idFicha} />
    </>
  );
}
