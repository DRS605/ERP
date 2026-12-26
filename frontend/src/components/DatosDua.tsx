import { useCallback, useRef, useState, type Dispatch, type ReactNode, type SetStateAction } from "react";
import type { CuentaElegible } from "../lib/cuentasContables";
import type { CentroCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { describirCuenta } from "../lib/cuentasContables";
import type { FacturaCompra, FacturaCompraAbierta, FacturaCompraEnLista } from "../lib/facturasCompra";
import { cantidad, eur, fecha } from "../lib/format";
import {
  basesCalculadas, CLASES_DUA, conFacturas, deAnterior, GRAVAMENES, gravamenVacio, PAGOS_DUA, SITUACIONES_DUA, sumaGravamenes, tipoVacio, type ClaseDua, type DuaEnLista, type FacturaImportada, type FormularioDua, type InicioDua, type ListaDuas, type PagoDua,
} from "../lib/importaciones";
import { etiquetaImpuesto, type Impuesto } from "../lib/impuestos";
import { redondear } from "../lib/redondeo";
import type { Opcion } from "../lib/tipos";
import { Buscador } from "./Buscador";
import { BuscadorProveedor } from "./BuscadorProveedor";
import { SelectorCentroCoste } from "./CentroCoste";
import { Enlace } from "./Enlace";
import { Campo, SelectorMaestro } from "./Ficha";
import { ImputarAlbaranes } from "./ImputarAlbaranes";
import { Imputada } from "./LineasFacturaCompra";
import { MarcaFilas, marcarFilas } from "./MarcaFilas";
import { Modal } from "./Modal";
import { SelectorIva } from "./SelectorIva";
import { TotalDocumento } from "./TotalDocumento";

const CLASES_IVA = ["Ordinario", "Igic", "Exento", "Importacion"];
/** Los tipos que liquida una aduana. */
export const impuestosDeImportacion = (lista: readonly Impuesto[]) => lista.filter((i) => CLASES_IVA.includes(i.clase ?? "Ordinario"));

/** Las facturas de una declaración: al cambiarlas llegan sus albaranes, su valor y las bases de cada impuesto. */
export function useFacturasDeDua(setForm: Dispatch<SetStateAction<FormularioDua>>, general: string) {
  const [inicio, setInicio] = useState<InicioDua | null>(null);
  const actual = useRef<InicioDua | null>(null);
  const elGeneral = useRef(general);
  elGeneral.current = general;
  const leer = useCallback(async (ids: string[]) => {
    const ahora = await api.get<InicioDua>(`/compras/importaciones/nueva${ids.length > 0 ? `?${ids.map((id) => `factura=${id}`).join("&")}` : ""}`);
    setInicio(ahora);
    return ahora;
  }, []);
  /** Lee las que hay, sin cambiar lo escrito. */
  const empezar = useCallback(async (ids: string[]) => (actual.current = await leer(ids)), [leer]);
  const cambiar = useCallback(async (ids: string[]) => {
    const antes = actual.current;
    const ahora = await leer(ids);
    actual.current = ahora;
    setForm((f) => conFacturas(f, antes, ahora, elGeneral.current));
  }, [leer, setForm]);
  return { inicio, empezar, cambiar };
}

interface Props {
  form: FormularioDua;
  setForm: Dispatch<SetStateAction<FormularioDua>>;
  inicio: InicioDua | null;
  onFacturas: (ids: string[]) => Promise<void>;
  impuestos: Impuesto[];
  centros: CentroCoste[];
  formasPago: Opcion[];
  plan: CuentaElegible[];
  /** Los importes que calcula el servidor. */
  prevista: FacturaCompra | null;
  alDia: boolean;
  /** Una que ya está registrada: no cambia de clase. */
  registrada?: boolean;
  serie?: ReactNode;
}

/** Los datos de una declaración aduanera: cabecera, representante, facturas que despacha, aranceles e IVA a la importación. */
export function CamposDua({ form: f, setForm, inicio, onFacturas, impuestos, centros, formasPago, plan, prevista, alDia, registrada, serie }: Props) {
  const poner = (cambio: Partial<FormularioDua>) => setForm((x) => ({ ...x, ...cambio }));
  const [buscando, setBuscando] = useState(false);
  const general = impuestos[0]?.codigo ?? "IVA21";
  const complementaria = f.clase === "Complementaria";
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Tipo de documento" id="dua_clase">
          <select id="dua_clase" value={f.clase} disabled={registrada} onChange={(e) => poner({ clase: e.target.value as ClaseDua })}>
            {Object.entries(CLASES_DUA).map(([valor, c]) => <option key={valor} value={valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta={complementaria ? "Nº de liquidación" : "Nº de referencia (MRN)"} id="dua_numero">
          <input id="dua_numero" className="mono" maxLength={complementaria ? 43 : 18} autoComplete="off" value={f.numero} onChange={(e) => poner({ numero: e.target.value.toUpperCase() })} />
        </Campo>
        <Campo etiqueta={complementaria ? "Fecha de la liquidación" : "Fecha de admisión"} id="dua_admision"><input id="dua_admision" type="date" value={f.fechaAdmision} onChange={(e) => poner({ fechaAdmision: e.target.value })} /></Campo>
        <Campo etiqueta="Aduana" id="dua_aduana"><input id="dua_aduana" maxLength={120} value={f.aduana} onChange={(e) => poner({ aduana: e.target.value })} /></Campo>
        <Campo etiqueta="Fecha de registro" id="dua_fecha"><input id="dua_fecha" type="date" value={f.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>
        <Campo etiqueta="Centro de coste" id="dua_centro"><SelectorCentroCoste id="dua_centro" centros={centros} valor={f.centroCosteId} vacio="Sin asignar" onCambio={(centroCosteId) => poner({ centroCosteId })} /></Campo>
        {serie}
      </div>
      {f.clase !== "Importacion" && <Anterior form={f} setForm={setForm} poner={poner} general={general} registrada={registrada} />}

      <h3 className="seccion-ficha">Liquidación</h3>
      <div className="rejilla">
        <div className="campo ancho-3">
          <label id="dua_lpago">Pago a la aduana</label>
          <div className="segmentado" role="group" aria-labelledby="dua_lpago">
            {(Object.keys(PAGOS_DUA) as PagoDua[]).map((p) => <button key={p} type="button" className={f.pago === p ? "activo" : ""} aria-pressed={f.pago === p} onClick={() => poner({ pago: p })}>{PAGOS_DUA[p]}</button>)}
          </div>
        </div>
        <div className="campo ancho-3">
          <label id="dua_liva">Ingreso del IVA</label>
          <div className="segmentado" role="group" aria-labelledby="dua_liva">
            {[false, true].map((x) => <button key={String(x)} type="button" className={f.diferido === x ? "activo" : ""} aria-pressed={f.diferido === x} onClick={() => poner({ diferido: x })}>{x ? "Diferido al modelo 303" : "En la aduana"}</button>)}
          </div>
        </div>
        {f.pago === "Aduana" ? (
          <Campo etiqueta="Forma de pago" id="dua_forma"><SelectorMaestro id="dua_forma" valor={f.formaPagoId} opciones={formasPago} onCambio={(formaPagoId) => poner({ formaPagoId })} /></Campo>
        ) : f.representante && !buscando ? (
          <div className="campo ancho-6">
            <p className="elegido-documento">
              <span>Representante aduanero</span> <strong><Enlace a={`/proveedores/${f.representante.id}`}>{f.representante.nombre}</Enlace></strong>
              <button type="button" className="btn small ghost" aria-label="Cambiar el representante aduanero" onClick={() => setBuscando(true)}>Cambiar</button>
            </p>
          </div>
        ) : (
          <>
            <Campo etiqueta="Representante aduanero" id="dua_repre" ancho={4}><BuscadorProveedor id="dua_repre" autoFocus={buscando} onElegir={(p) => { poner({ representante: { id: p.id, nombre: p.nombre } }); setBuscando(false); }} /></Campo>
            {buscando && <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => setBuscando(false)}>Cancelar</button></div>}
          </>
        )}
      </div>

      {f.clase !== "Complementaria" && <FacturasImportadas facturas={f.facturas} pendientes={inicio?.pendientes ?? []} fijas={f.clase === "Rectificacion" && !!f.anteriorId} onCambio={onFacturas} />}
      <Gravamenes form={f} setForm={setForm} poner={poner} plan={plan} suyos={inicio?.albaranes.map((a) => a.id) ?? []} />
      <IvaImportacion form={f} setForm={setForm} poner={poner} impuestos={impuestosDeImportacion(impuestos)} prevista={prevista} />
      <TotalesDua valor={Number(f.valorEnAduana) || 0} aranceles={sumaGravamenes(f)} factura={prevista} alDia={alDia} />
    </>
  );
}

const buscarDuas = async (texto: string) => ((await api.get<ListaDuas>(`/compras/importaciones?texto=${encodeURIComponent(texto)}`))?.declaraciones ?? []).filter((d) => d.clase === "Importacion" && d.situacion !== "Anulado").slice(0, 20);

/** La declaración que se rectifica o se complementa: una registrada, o su número y su fecha. */
function Anterior({ form: f, setForm, poner, general, registrada }: { form: FormularioDua; setForm: Props["setForm"]; poner: (cambio: Partial<FormularioDua>) => void; general: string; registrada?: boolean }) {
  const [error, setError] = useState("");
  const [otra, setOtra] = useState(false);
  const elegir = (d: DuaEnLista) => {
    setError("");
    api.get<FacturaCompraAbierta>(`/compras/facturas/${d.id}`).then((a) => setForm((x) => deAnterior(x, a.factura, general))).catch((e: Error) => setError(e.message));
  };
  const rectifica = f.clase === "Rectificacion";
  const etiqueta = rectifica ? "Declaración rectificada" : "Declaración de origen";
  if (f.anteriorId) {
    return (
      <p className="elegido-documento">
        <span>{etiqueta}</span> <strong><Enlace a={`/importaciones/${f.anteriorId}`} className="mono">{f.anteriorNumero}</Enlace></strong> {f.anteriorFecha && <span>{fecha(f.anteriorFecha)}</span>}
        {!registrada && <button type="button" className="btn small ghost" onClick={() => poner({ anteriorId: "", anteriorNumero: "", anteriorFecha: "" })}>Cambiar</button>}
      </p>
    );
  }
  return (
    <>
      <div className="rejilla">
        {otra ? (
          <>
            {!rectifica && <Campo etiqueta="Nº de la declaración de origen" id="dua_antnum"><input id="dua_antnum" className="mono" maxLength={18} value={f.anteriorNumero} onChange={(e) => poner({ anteriorNumero: e.target.value.toUpperCase() })} /></Campo>}
            <Campo etiqueta="Fecha de admisión original" id="dua_antfecha"><input id="dua_antfecha" type="date" value={f.anteriorFecha} onChange={(e) => poner({ anteriorFecha: e.target.value })} /></Campo>
          </>
        ) : (
          <Campo etiqueta={etiqueta} id="dua_anterior" ancho={4}>
            <Buscador<DuaEnLista> id="dua_anterior" buscar={buscarDuas} onElegir={elegir} etiqueta="Declaraciones registradas" nada="Sin resultados."
              fila={(d) => <><strong className="mono">{d.mrn}</strong><span className="dato-menor">{[fecha(d.fechaAdmision), d.aduana, d.facturas.map((x) => x.proveedor).filter((x, i, l) => x && l.indexOf(x) === i).join(", ")].filter(Boolean).join(" · ")}</span></>} />
          </Campo>
        )}
        <div className="campo ancho-2 casilla-campo"><button type="button" className="btn small ghost" onClick={() => setOtra((x) => !x)}>{otra ? "Buscar declaración" : "Declaración sin registrar"}</button></div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
    </>
  );
}

/** Las facturas de los proveedores de fuera cuya mercancía se despacha. */
export function FacturasImportadas({ facturas, pendientes, fijas, onCambio }: { facturas: FacturaImportada[]; pendientes?: FacturaCompraEnLista[]; fijas?: boolean; onCambio?: (ids: string[]) => Promise<void> }) {
  const [eligiendo, setEligiendo] = useState(false);
  const [error, setError] = useState("");
  const ids = facturas.map((x) => x.facturaId);
  const cambia = onCambio && !fijas;
  const quitar = (id: string) => void onCambio!(ids.filter((x) => x !== id)).catch((e: Error) => setError(e.message));
  if (!cambia && facturas.length === 0) return null;
  return (
    <>
      <h3 className="seccion-ficha">Facturas importadas</h3>
      {facturas.length > 0 && (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-dua" aria-label="Facturas importadas">
            <thead><tr><th>Factura</th><th>Proveedor</th><th>Fecha</th><th className="num">Importe</th>{cambia && <th />}</tr></thead>
            <tbody>
              {facturas.map((x) => (
                <tr key={x.facturaId}>
                  <td data-titulo="Factura"><Enlace a={`/facturas-compra/${x.facturaId}`} className="mono entero">{x.numeroProveedor ?? x.numero}</Enlace></td>
                  <td data-titulo="Proveedor">{x.proveedor}</td>
                  <td data-titulo="Fecha">{fecha(x.fecha)}</td>
                  <td data-titulo="Importe" className="num">{eur(x.total)}</td>
                  {cambia && <td className="acciones-fila"><button type="button" className="btn small terciario peligro" aria-label={`Quitar la factura ${x.numeroProveedor ?? x.numero}`} onClick={() => quitar(x.facturaId)}>✕</button></td>}
                </tr>
              ))}
            </tbody>
            {facturas.length > 1 && <tfoot><tr><td colSpan={3}>Total</td><td className="num">{eur(redondear(facturas.reduce((t, x) => t + x.total, 0)))}</td>{cambia && <td />}</tr></tfoot>}
          </table>
        </div>
      )}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {cambia && <div className="botones-lineas bajo-tabla"><button type="button" className="btn small secondary" onClick={() => setEligiendo(true)}>+ Añadir facturas</button></div>}
      {eligiendo && <ElegirFacturas pendientes={(pendientes ?? []).filter((p) => !ids.includes(p.id))} onCerrar={() => setEligiendo(false)} onElegir={async (nuevas) => { await onCambio!([...ids, ...nuevas]); setEligiendo(false); }} />}
    </>
  );
}

function ElegirFacturas({ pendientes, onElegir, onCerrar }: { pendientes: FacturaCompraEnLista[]; onElegir: (ids: string[]) => Promise<void>; onCerrar: () => void }) {
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const marcar = (claves: string[], marcado: boolean) => setElegidas((antes) => marcarFilas(antes, claves, marcado));
  return (
    <Modal titulo="Facturas pendientes de DUA" ancho={760} textoGuardar="Añadir" onCerrar={onCerrar} onGuardar={pendientes.length === 0 ? undefined : async () => {
      if (elegidas.size === 0) throw new Error("Selecciona alguna factura.");
      await onElegir([...elegidas]);
    }}>
      {pendientes.length === 0 ? <p className="vacio-ficha">Sin facturas de importación pendientes.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-dua" aria-label="Facturas pendientes de DUA">
            <thead><tr><th><MarcaFilas claves={pendientes.map((p) => p.id)} elegidos={elegidas} onMarcar={marcar} etiqueta="Seleccionar todas" /></th><th>Factura</th><th>Proveedor</th><th>Fecha</th><th className="num">Importe</th></tr></thead>
            <tbody>
              {pendientes.map((p) => (
                <tr key={p.id}>
                  <td><MarcaFilas claves={[p.id]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Seleccionar ${p.numeroProveedor ?? p.numero}`} /></td>
                  <td data-titulo="Factura" className="mono">{p.numeroProveedor ?? p.numero}</td>
                  <td data-titulo="Proveedor">{p.proveedor}</td>
                  <td data-titulo="Fecha">{fecha(p.fechaFactura)}</td>
                  <td data-titulo="Importe" className="num">{eur(p.total)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}

const nombreGravamen = (codigo: string) => GRAVAMENES.find((g) => g.codigo === codigo)?.nombre;

/** Los aranceles y los demás gravámenes que no son IVA: van al coste de la mercancía. */
function Gravamenes({ form: f, setForm, poner, plan, suyos }: { form: FormularioDua; setForm: Props["setForm"]; poner: (cambio: Partial<FormularioDua>) => void; plan: CuentaElegible[]; suyos: string[] }) {
  const [imputando, setImputando] = useState(false);
  const cambiar = (clave: number, cambio: Partial<FormularioDua["gravamenes"][number]>) => setForm((x) => ({ ...x, gravamenes: x.gravamenes.map((g) => (g.clave === clave ? { ...g, ...cambio } : g)) }));
  const libre = GRAVAMENES.find((g) => !f.gravamenes.some((x) => x.codigo === g.codigo))?.codigo ?? "";
  return (
    <>
      <h3 className="seccion-ficha">Valor en aduana y gravámenes</h3>
      <div className="rejilla">
        <Campo etiqueta="Valor en aduana (€)" id="dua_valor"><input id="dua_valor" className="num" type="number" step="0.01" value={f.valorEnAduana} onChange={(e) => poner({ valorEnAduana: e.target.value })} /></Campo>
      </div>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-dua" aria-label="Aranceles y gravámenes">
          <thead><tr><th>Gravamen</th><th>Cuenta contable</th><th className="num">Importe (€)</th><th /></tr></thead>
          <tbody>
            {f.gravamenes.map((g, i) => {
              const nombre = g.descripcion.trim() || `gravamen ${i + 1}`;
              const cuenta = g.cuenta.trim().length >= 3 && plan.length > 0 ? describirCuenta(g.cuenta.trim(), plan)?.nombre ?? "La cuenta no existe en el plan contable" : "";
              return (
                <tr key={g.clave}>
                  <td data-titulo="Gravamen">
                    <div>
                      <select aria-label={`Gravamen ${i + 1}`} value={nombreGravamen(g.codigo) ? g.codigo : ""} onChange={(e) => cambiar(g.clave, { codigo: e.target.value, descripcion: nombreGravamen(e.target.value) ?? "" })}>
                        {GRAVAMENES.map((x) => <option key={x.codigo} value={x.codigo}>{x.codigo} · {x.nombre}</option>)}
                        <option value="">Otros gravámenes</option>
                      </select>
                      {!nombreGravamen(g.codigo) && <input aria-label={`Descripción del gravamen ${i + 1}`} placeholder="Descripción" maxLength={300} value={g.descripcion} onChange={(e) => cambiar(g.clave, { descripcion: e.target.value })} />}
                    </div>
                  </td>
                  <td data-titulo="Cuenta contable"><div><input className="mono" inputMode="numeric" maxLength={12} list="dua_plan" aria-label={`Cuenta contable de ${nombre}`} value={g.cuenta} onChange={(e) => cambiar(g.clave, { cuenta: e.target.value })} />{cuenta && <span className="dato-menor">{cuenta}</span>}</div></td>
                  <td data-titulo="Importe" className="num"><input className="num" type="number" step="0.01" aria-label={`Importe de ${nombre}`} value={g.importe} onChange={(e) => cambiar(g.clave, { importe: e.target.value })} /></td>
                  <td className="acciones-fila">{f.gravamenes.length > 1 && <button type="button" className="btn small terciario peligro" aria-label={`Quitar ${nombre}`} onClick={() => setForm((x) => ({ ...x, gravamenes: x.gravamenes.filter((y) => y.clave !== g.clave) }))}>✕</button>}</td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <datalist id="dua_plan">{["6", "2", "3", "5"].flatMap((g) => plan.filter((c) => c.codigo.startsWith(g))).map((c) => <option key={c.codigo} value={c.codigo}>{c.nombre}</option>)}</datalist>
      <div className="botones-lineas bajo-tabla">
        <button type="button" className="btn small secondary" onClick={() => setForm((x) => ({ ...x, gravamenes: [...x.gravamenes, gravamenVacio(libre)] }))}>+ Añadir gravamen</button>
        <button type="button" className="btn small secondary" onClick={() => setImputando(true)}>Imputación al coste</button>
      </div>
      {!!f.imputa?.albaranes.length && <Imputada imputacion={f.imputa} />}
      {imputando && <ImputarAlbaranes linea="Aranceles y gravámenes" valor={f.imputa ?? undefined} suyos={suyos} onCerrar={() => setImputando(false)} onAceptar={(imputa) => { poner({ imputa }); setImputando(false); }} />}
    </>
  );
}

/** El IVA a la importación de cada tipo, con su base y su cuota tal como están en la declaración. */
function IvaImportacion({ form: f, setForm, poner, impuestos, prevista }: { form: FormularioDua; setForm: Props["setForm"]; poner: (cambio: Partial<FormularioDua>) => void; impuestos: Impuesto[]; prevista: FacturaCompra | null }) {
  const bases = basesCalculadas(f);
  const cambiar = (n: number, cambio: Partial<FormularioDua["impuestos"][number]>) => setForm((x) => ({ ...x, impuestos: x.impuestos.map((i, k) => (k === n ? { ...i, ...cambio } : i)) }));
  const calculado = (codigo: string) => prevista?.desglose.find((d) => d.codigoIva === codigo);
  const conRecargo = !!prevista?.desglose.some((d) => d.porcentajeRecargo !== 0);
  const libre = impuestos.find((i) => !f.impuestos.some((x) => x.codigoIva === i.codigo));
  return (
    <>
      <h3 className="seccion-ficha">IVA a la importación</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-dua" aria-label="IVA a la importación">
          <thead><tr><th>Impuesto</th><th className="num">Base (€)</th><th className="num">Cuota (€)</th>{conRecargo && <th className="num">Recargo (€)</th>}<th className="num">Deducible, %</th><th /></tr></thead>
          <tbody>
            {f.impuestos.map((i, n) => {
              const tipo = impuestos.find((x) => x.codigo === i.codigoIva);
              const nombre = tipo ? etiquetaImpuesto(tipo) : i.codigoIva;
              const base = i.base === "" ? bases[n] : Number(i.base);
              const c = calculado(i.codigoIva);
              const cuota = redondear((base * (tipo?.porcentaje ?? 0)) / 100);
              const ajustado = i.base !== "" || i.cuota !== "" || i.recargo !== "";
              return (
                <tr key={n}>
                  <td data-titulo="Impuesto"><SelectorIva valor={i.codigoIva} opciones={impuestos.filter((x) => x.codigo === i.codigoIva || !f.impuestos.some((y) => y.codigoIva === x.codigo))} nombre={`Impuesto ${n + 1}`} onCambio={(codigoIva) => cambiar(n, { codigoIva, cuota: "", recargo: "" })} /></td>
                  <td data-titulo="Base" className="num"><input className="num" type="number" step="0.01" aria-label={`Base de ${nombre}`} value={i.base === "" ? String(bases[n]) : i.base} onChange={(e) => cambiar(n, { base: e.target.value, cuota: "", recargo: "" })} /></td>
                  <td data-titulo="Cuota" className="num"><input className="num" type="number" step="0.01" aria-label={`Cuota de ${nombre}`} value={i.cuota === "" ? String(cuota) : i.cuota} onChange={(e) => cambiar(n, { cuota: e.target.value })} /></td>
                  {conRecargo && <td data-titulo="Recargo" className="num"><input className="num" type="number" step="0.01" aria-label={`Recargo de ${nombre}`} value={i.recargo === "" ? String(c?.recargo ?? 0) : i.recargo} onChange={(e) => cambiar(n, { recargo: e.target.value })} /></td>}
                  <td data-titulo="Deducible, %" className="num"><input className="num" type="number" min="0" max="100" step="any" aria-label={`Porcentaje deducible de ${nombre}`} value={i.deducible === "" ? String(c?.porcentajeDeducible ?? 100) : i.deducible} onChange={(e) => cambiar(n, { deducible: e.target.value })} /></td>
                  <td className="acciones-fila">
                    <div className="acciones-fila">
                      {ajustado && <button type="button" className="btn small terciario" aria-label={`Calcular la base y la cuota de ${nombre}`} onClick={() => cambiar(n, { base: "", cuota: "", recargo: "" })}>Calcular</button>}
                      {f.impuestos.length > 1 && <button type="button" className="btn small terciario peligro" aria-label={`Quitar ${nombre}`} onClick={() => poner({ impuestos: f.impuestos.filter((_, k) => k !== n) })}>✕</button>}
                    </div>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {libre && <div className="botones-lineas bajo-tabla"><button type="button" className="btn small secondary" onClick={() => poner({ impuestos: [...f.impuestos, { ...tipoVacio(libre.codigo), base: "0" }] })}>+ Añadir impuesto</button></div>}
    </>
  );
}

/** Lo que liquida la aduana. El IVA diferido no se paga con ella: se ingresa en el modelo 303 del periodo. */
export function TotalesDua({ valor, aranceles, factura: f, alDia = true }: { valor: number; aranceles: number; factura: FacturaCompra | null; alDia?: boolean }) {
  const cuota = redondear((f?.desglose ?? []).reduce((t, d) => t + d.cuota + d.recargo, 0));
  return (
    <div className={`totales-documento${alDia ? "" : " calculando"}`}>
      <TotalDocumento etiqueta="Valor en aduana" valor={eur(valor)} />
      <TotalDocumento etiqueta="Aranceles y gravámenes" valor={eur(aranceles)} />
      <TotalDocumento etiqueta={f?.dua?.diferido ? "IVA diferido" : "IVA a la importación"} valor={eur(cuota)} />
      <TotalDocumento etiqueta="Total a pagar en la aduana" valor={eur(f?.dua?.liquidado ?? 0)} fuerte />
    </div>
  );
}

/** Los aranceles y el IVA de una declaración que no se está corrigiendo. */
export function ImportesDuaLeidos({ factura: f, impuestos, plan }: { factura: FacturaCompra; impuestos: Impuesto[]; plan: CuentaElegible[] }) {
  const lineas = f.lineas.filter((l) => l.importe !== 0);
  const imputa = f.lineas.find((l) => l.imputa?.albaranes.length)?.imputa;
  return (
    <>
      {lineas.length > 0 && (
        <>
          <h3 className="seccion-ficha">Aranceles y gravámenes</h3>
          <table className="tabla-ficha tabla-dua" aria-label="Aranceles y gravámenes">
            <thead><tr><th>Gravamen</th><th>Cuenta contable</th><th className="num">Importe</th></tr></thead>
            <tbody>
              {lineas.map((l) => (
                <tr key={l.id}>
                  <td data-titulo="Gravamen">{l.referenciaProveedor && `${l.referenciaProveedor} · `}{l.descripcion}</td>
                  <td data-titulo="Cuenta contable">{l.cuenta && `${l.cuenta}${describirCuenta(l.cuenta, plan) ? ` · ${describirCuenta(l.cuenta, plan)!.nombre}` : ""}`}</td>
                  <td data-titulo="Importe" className="num">{eur(l.importe)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {imputa && <Imputada imputacion={imputa} />}
      <h3 className="seccion-ficha">IVA a la importación</h3>
      <table className="tabla-ficha tabla-dua" aria-label="IVA a la importación">
        <thead><tr><th>Impuesto</th><th className="num">Base</th><th className="num">Cuota</th><th className="num">Deducible</th></tr></thead>
        <tbody>
          {f.desglose.map((d) => (
            <tr key={d.codigoIva}>
              <td data-titulo="Impuesto">{impuestos.find((i) => i.codigo === d.codigoIva)?.nombre ?? `${d.codigoIva} · ${cantidad(d.porcentajeIva)} %`}</td>
              <td data-titulo="Base" className="num">{eur(d.base)}</td>
              <td data-titulo="Cuota" className="num">{eur(redondear(d.cuota + d.recargo))}</td>
              <td data-titulo="Deducible" className="num">{eur(d.cuotaDeducible)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <TotalesDua valor={f.dua?.valorEnAduana ?? 0} aranceles={redondear(lineas.reduce((t, l) => t + l.importe, 0))} factura={f} />
    </>
  );
}

/** La situación de una declaración. */
export function SituacionDeDua({ situacion }: { situacion: DuaEnLista["situacion"] }) {
  const s = SITUACIONES_DUA[situacion];
  return <span className={`pill ${s.clase}`}>{s.nombre}</span>;
}
