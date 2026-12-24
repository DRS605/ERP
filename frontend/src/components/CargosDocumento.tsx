import { useState, type ReactNode } from "react";
import {
  BASES_CARGO, calculosEn, cargoNuevo, conDestino, cuantoEs, DESTINOS_CARGO, enTotales, enumerarCargos, partesDetalle, REPARTOS_CARGO, suplidosDe, useCargosGuardados, vaEnLaMercancia, vanAparte, cargoEscrito, type BaseCargo, type CalculoCargo, type CargoDeLinea, type CargoEscrito,
  type CargosPrevistos, type CargoVenta, type ControlCargos, type DatosCargo, type DestinoCargo, type RepartoCargo,
} from "../lib/cargosVenta";
import { etiquetaCorta, impuestosDeVenta, ivaGeneral, type Impuesto } from "../lib/impuestos";
import { useDinero, useMonedaEnUso } from "../lib/moneda";
import type { IvaRegimen } from "../lib/regimenIva";
import { EnEuros } from "./CampoDivisa";
import { CamposDetalleCargo, queSeDice } from "./CamposDetalleCargo";
import { TotalDocumento } from "./TotalDocumento";
import { codigoIvaEfectivo } from "../lib/totalesVenta";
import { SelectorIva } from "./SelectorIva";

interface Opcion<T> { valor: T; nombre: string }
const SOLO_CARGO: Opcion<"cargo" | "abono">[] = [{ valor: "cargo", nombre: "Cargo" }];
const CARGO_O_ABONO: Opcion<"cargo" | "abono">[] = [...SOLO_CARGO, { valor: "abono", nombre: "Abono" }];
/** «Para Transportes Vega · cuenta 7590001» */
const enFrase = (partes: string[]) => partes.join(" · ").replace(/^./, (l) => l.toLocaleUpperCase("es"));
export function Elegir<T extends string>({ nombre, valor, opciones, onCambio, id }: { nombre?: string; valor: T; opciones: Opcion<T>[]; onCambio: (valor: T) => void; id?: string }) {
  return <select id={id} aria-label={nombre} value={valor} onChange={(e) => onCambio(e.target.value as T)}>{opciones.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}</select>;
}

/** Los cargos y abonos de un documento de venta mientras se escribe: cuánto son, a dónde van y lo que suman. */
export function CargosDocumento({ control, impuestos, ivaRegimen }: { control: ControlCargos; impuestos: Impuesto[]; ivaRegimen?: IvaRegimen | null }) {
  const { lista, cambiar, enLaFactura, error, previstos } = control;
  const moneda = useMonedaEnUso();
  const { divisa } = moneda;
  const { dinero } = useDinero();
  const guardados = useCargosGuardados(moneda);
  const [abiertos, setAbiertos] = useState<string[]>([]);
  const deVenta = impuestosDeVenta(impuestos);
  const poner = (clave: string, cambio: Partial<CargoEscrito>) => cambiar((antes) => antes.map((c) => (c.clave === clave ? { ...c, ...cambio } : c)));
  const subir = (i: number) => cambiar((antes) => [...antes.slice(0, i - 1), antes[i], antes[i - 1], ...antes.slice(i + 1)]);
  return (
    <section className="cargos-documento" aria-label="Cargos y abonos">
      {lista.length > 0 && (
        <>
          <h3 className="seccion-ficha">Cargos y abonos</h3>
          {lista.map((c, i) => {
            const cual = c.concepto.trim() || `el cargo ${i + 1}`;
            const suIva = codigoIvaEfectivo(c.codigoIva, impuestos, ivaRegimen);
            const suma = control.cargo(c.clave);
            const abierto = abiertos.includes(c.clave);
            const suplido = c.destino === "Suplido";
            return (
              <div key={c.clave} className="linea-cargo">
                <input aria-label={`Concepto de ${c.concepto.trim() ? cual : `cargo ${i + 1}`}`} placeholder="Concepto" maxLength={200} autoFocus={!c.concepto && !c.porDefecto} value={c.concepto} onChange={(e) => poner(c.clave, { concepto: e.target.value })} />
                <Elegir nombre={`Cargo o abono: ${cual}`} valor={c.esAbono ? "abono" : "cargo"} opciones={suplido ? SOLO_CARGO : CARGO_O_ABONO} onCambio={(v) => poner(c.clave, { esAbono: v === "abono" })} />
                <input type="number" step="any" min={0} className="num" aria-label={`Valor de ${cual}`} placeholder="Valor" value={c.valor} onChange={(e) => poner(c.clave, { valor: e.target.value })} />
                <Elegir<CalculoCargo> nombre={`Cómo se calcula ${cual}`} valor={c.calculo} opciones={suplido ? calculosEn(divisa).slice(0, 1) : calculosEn(divisa)} onCambio={(calculo) => poner(c.clave, { calculo })} />
                <span className={`num suma${control.alDia ? "" : " calculando"}`}>{suma && dinero(suma.importe)}</span>
                <button type="button" className="btn small ghost" aria-label={`Quitar ${cual}`} onClick={() => cambiar((antes) => antes.filter((x) => x.clave !== c.clave))}>×</button>
                <div className="a-donde">
                  <Elegir<DestinoCargo> nombre={`A dónde va ${cual}`} valor={c.destino} opciones={DESTINOS_CARGO}
                    onCambio={(destino) => { poner(c.clave, { ...conDestino(destino), codigoIva: c.codigoIva || ivaGeneral(impuestos) }); if (destino === "Suplido") setAbiertos((a) => [...a.filter((x) => x !== c.clave), c.clave]); }} />
                  {c.calculo === "Importe" && vaEnLaMercancia(c) && <Elegir<RepartoCargo> nombre={`Reparto de ${cual}`} valor={c.reparto} opciones={REPARTOS_CARGO} onCambio={(reparto) => poner(c.clave, { reparto })} />}
                  {c.calculo === "Porcentaje" && <Elegir<BaseCargo> nombre={`Sobre qué se calcula ${cual}`} valor={c.base} opciones={BASES_CARGO} onCambio={(base) => poner(c.clave, { base })} />}
                  {c.destino === "Aparte" && (ivaRegimen && suIva === ivaRegimen.codigo ? <span title={ivaRegimen.nombre}>{etiquetaCorta(ivaRegimen)}</span>
                    : <SelectorIva corto valor={c.codigoIva} opciones={deVenta} nombre={`IVA de ${cual}`} onCambio={(codigoIva) => poner(c.clave, { codigoIva })} />)}
                  {i > 0 && <button type="button" className="enlace" aria-label={`Subir ${cual}`} onClick={() => subir(i)}>Subir</button>}
                  <button type="button" className="enlace" aria-expanded={abierto} aria-label={`${queSeDice(c)} de ${cual}`} onClick={() => setAbiertos((a) => (abierto ? a.filter((x) => x !== c.clave) : [...a, c.clave]))}>
                    {(!abierto && enFrase([...(suplido && c.justificante?.trim() ? [c.justificante.trim()] : []), ...partesDetalle(c)])) || queSeDice(c)}
                  </button>
                  {c.porDefecto && <span className="pill">Se aplica siempre</span>}
                </div>
                {abierto && <CamposDetalleCargo id={c.clave} que={cual} valor={c} onCambio={(detalle) => poner(c.clave, detalle)} />}
              </div>
            );
          })}
        </>
      )}
      <div className="anadir-cargo">
        <button type="button" className="btn small ghost" onClick={() => cambiar((antes) => [...antes, cargoNuevo(ivaGeneral(impuestos))])}>+ Añadir cargo o abono</button>
        {guardados.length > 0 && (
          <select aria-label="Añadir un cargo o abono guardado" value="" onChange={(e) => { const elegido = guardados[Number(e.target.value)]; if (elegido) cambiar((antes) => [...antes, cargoEscrito(elegido)]); }}>
            <option value="">+ Añadir uno guardado</option>
            {guardados.map((g, i) => <option key={i} value={i}>{g.concepto} · {cuantoEs(g, divisa)}</option>)}
          </select>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {previstos?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      <EnLaFactura cargos={enLaFactura} />
    </section>
  );
}

/** Los que van aparte y se aplican siempre no están en el documento: los pone la factura. */
export function EnLaFactura({ cargos }: { cargos: DatosCargo[] }) {
  const { divisa } = useMonedaEnUso();
  return cargos.length === 0 ? null : <p className="nota-totales" role="note">En la factura se {cargos.length === 1 ? "añade" : "añaden"} además {cargos.map((c) => `${c.concepto} (${cuantoEs(c, divisa)})`).join(", ")}.</p>;
}

/**
 * Lo que los cargos y abonos le hacen a una línea: en cuánto se queda su precio y lo que suman a su coste.
 * @param precio Donde ya se lee el precio con ellos no hace falta: solo se dice lo que lleva.
 */
export function NotaCargos({ precio, cargos }: { precio?: number | null; cargos: CargoDeLinea[] | undefined }) {
  const { unitario } = useDinero();
  const suman = (destino: DestinoCargo) => (cargos ?? []).filter((c) => c.destino === destino && c.porUnidad !== 0);
  const conSigno = (n: number) => `${n < 0 ? "" : "+"}${unitario(n)}`;
  const [enPrecio, coste] = [suman("EnElPrecio"), suman("SoloCoste")];
  if (enPrecio.length + coste.length === 0) return null;
  const enumerados = (lista: CargoDeLinea[]) => lista.map((c) => `${c.concepto} ${conSigno(c.porUnidad)}${c.acreedor ? ` para ${c.acreedor.nombre}` : ""}`).join(" y ");
  if (precio === undefined) return <span className="nota-cargos">{[enPrecio.length > 0 && `Incluye ${enumerados(enPrecio)}`, coste.length > 0 && `Al coste, ${enumerados(coste)}`].filter(Boolean).join(". ")}</span>;
  return (
    <span className="nota-cargos">
      {enPrecio.length > 0 && precio !== null && <>Queda en <strong>{unitario(precio)}</strong> con {enumerados(enPrecio)}. </>}
      {coste.length > 0 && <>A su coste se {coste.length === 1 ? "suma" : "suman"} {enumerados(coste)}.</>}
    </span>
  );
}

/** Dónde han ido los cargos y abonos de un documento que no se ven en sus líneas: en el precio de la mercancía o solo en su coste. Y lo que tienen de puertas adentro. */
export function ResumenCargos({ cargos }: { cargos: CargoVenta[] | null | undefined }) {
  const { divisa } = useMonedaEnUso();
  const de = (destino: DestinoCargo) => (cargos ?? []).filter((c) => c.destino === destino);
  const [enPrecio, coste] = [de("EnElPrecio"), de("SoloCoste")];
  const conDetalle = (cargos ?? []).filter((c) => partesDetalle(c).length > 0);
  return (
    <>
      {enPrecio.length > 0 && <p className="nota-totales" role="note">Los precios ya llevan: {enumerarCargos(enPrecio, divisa)}.</p>}
      {coste.length > 0 && <p className="nota-totales" role="note">Solo como coste, sin cobrarlo: {enumerarCargos(coste, divisa)}.</p>}
      {conDetalle.length > 0 && <p className="nota-totales" role="note">El cliente no lo ve: {conDetalle.map((c) => `${c.concepto}, ${partesDetalle(c).join(", ")}`).join("; ")}.</p>}
    </>
  );
}

/** Los totales de un documento con cargos y abonos aparte: lo que suman las líneas, cada uno de ellos y lo que se diga después. */
export function FilasAparte({ cargos, neto }: { cargos: CargoVenta[] | null | undefined; neto: number }) {
  const { dinero } = useDinero();
  const aparte = vanAparte(cargos);
  return aparte.length === 0 ? null : (
    <>
      <TotalDocumento etiqueta="Suma de las líneas" valor={dinero(neto)} />
      {aparte.map((c, i) => <TotalDocumento key={i} etiqueta={enTotales(c)} valor={dinero(c.importe)} />)}
    </>
  );
}

/** Lo pagado por cuenta del cliente, detrás de los impuestos: está en el total, pero no en la base. */
export function FilasSuplidos({ cargos }: { cargos: CargoVenta[] | null | undefined }) {
  const { dinero } = useDinero();
  return <>{suplidosDe(cargos).map((c, i) => <TotalDocumento key={i} etiqueta={enTotales(c)} valor={dinero(c.importe)} />)}</>;
}

/** Los totales de lo que se está escribiendo: los calculados con sus cargos si lleva alguno o, si no, los de las líneas. */
export function TotalesEscritos({ totales, previstos, alDia = true, impuesto, plastico }: {
  totales: { base: number; iva: number; rec: number; total: number };
  previstos?: CargosPrevistos | null;
  alDia?: boolean;
  impuesto: string;
  /** El impuesto de los envases de plástico, que lo calculado en el servidor no lleva. */
  plastico?: { cuota: number; iva: number; rec: number };
}): ReactNode {
  const { dinero } = useDinero();
  const p = previstos?.totales;
  const mas = plastico ?? { cuota: 0, iva: 0, rec: 0 };
  const t = p ? { base: p.base + mas.cuota, iva: p.iva + mas.iva, rec: p.recargo + mas.rec, total: p.total + mas.cuota + mas.iva + mas.rec } : totales;
  return (
    <>
      <div className={`totales-documento${alDia ? "" : " calculando"}`}>
        {previstos && <FilasAparte cargos={previstos.cargos} neto={previstos.netoLineas} />}
        <TotalDocumento etiqueta="Base imponible" valor={dinero(t.base)} />
        <TotalDocumento etiqueta={impuesto} valor={dinero(t.iva)} />
        {t.rec !== 0 && <TotalDocumento etiqueta="Recargo de equivalencia" valor={dinero(t.rec)} />}
        <FilasSuplidos cargos={previstos?.cargos} />
        <TotalDocumento etiqueta="Total" valor={dinero(t.total)} fuerte />
      </div>
      <EnEuros total={t.total} />
    </>
  );
}
