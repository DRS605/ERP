import { useState, type ReactNode } from "react";
import {
  BASES_CARGO, calculosEn, cargoEscrito, cargoNuevo, conDestino, cuantoEs, delDocumento, DESTINOS_CARGO, enOtroAmbito, enTotales, enumerarCargos, partesDetalle, REPARTOS_CARGO, subirCargo, suplidosDe, vaEnLaMercancia, vanAparte, type BaseCargo, type CalculoCargo, type CargoDeLinea, type CargoEscrito,
  type CargosPrevistos, type CargoVenta, type ControlCargos, type DatosCargo, type DestinoCargo, type RepartoCargo,
} from "../lib/cargosVenta";
import { DESTINOS_COMPRA } from "../lib/conceptosCompra";
import { etiquetaCorta, impuestosDeCompra, impuestosDeVenta, ivaGeneral, type Impuesto } from "../lib/impuestos";
import { useDinero, useMonedaEnUso } from "../lib/moneda";
import type { IvaRegimen } from "../lib/regimenIva";
import { EnEuros } from "./CampoDivisa";
import { CamposDetalleCargo, queSeDice } from "./CamposDetalleCargo";
import { TotalDocumento } from "./TotalDocumento";
import { codigoIvaEfectivo } from "../lib/totalesVenta";
import { SelectorIva } from "./SelectorIva";

interface Opcion<T> { valor: T; nombre: string }
const SOLO_CARGO: Opcion<"cargo" | "abono">[] = [{ valor: "cargo", nombre: "Incremento" }];
const CARGO_O_ABONO: Opcion<"cargo" | "abono">[] = [...SOLO_CARGO, { valor: "abono", nombre: "Descuento" }];
/** «Para Transportes Vega · cuenta 7590001» */
export const enFrase = (partes: string[]) => partes.join(" · ").replace(/^./, (l) => l.toLocaleUpperCase("es"));
export function Elegir<T extends string>({ nombre, valor, opciones, onCambio, id }: { nombre?: string; valor: T; opciones: Opcion<T>[]; onCambio: (valor: T) => void; id?: string }) {
  return <select id={id} aria-label={nombre} value={valor} onChange={(e) => onCambio(e.target.value as T)}>{opciones.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}</select>;
}

/** Lo que hace falta para escribir los de un documento y los de sus líneas. */
export interface ParaEscribir {
  control: Pick<ControlCargos, "lista" | "cambiar" | "enLaFactura" | "previstos" | "cargo" | "error" | "alDia">;
  /** Es un documento de compra. Con lo que lleva uno nuevo. */
  compra?: { nuevo: (deLinea?: string) => CargoEscrito };
  impuestos: Impuesto[];
  ivaRegimen?: IvaRegimen | null;
  /** Los que la empresa tiene guardados para elegirlos. */
  guardados: DatosCargo[];
  /** Las líneas del documento: uno puede ser de una sola. */
  lineas: { clave: string; descripcion: string }[];
}
const TODO_EL_DOCUMENTO = "Documento completo";
const elGuardado = (g: DatosCargo, divisa: string) => `${g.concepto} · ${cuantoEs(g, divisa)}`;

/**
 * Uno que se está escribiendo: cuánto es, a qué línea se aplica, dónde se repercute y lo que suma.
 * @param n Su puesto entre los del documento o entre los de su línea.
 * @param linea La suya, con el IVA que lleva. Sin ella, es de todo el documento.
 */
function Concepto({ concepto: c, n, linea, control, compra, impuestos, ivaRegimen, guardados, lineas }: ParaEscribir & { concepto: CargoEscrito; n: number; linea?: { nombre: string; codigoIva: string } }) {
  const { cambiar } = control;
  const { divisa } = useMonedaEnUso();
  const { dinero } = useDinero();
  const [abierto, setAbierto] = useState(false);
  // Al comprar, sin decir otra cosa, es el de la línea o el del proveedor.
  const general = compra ? "" : ivaGeneral(impuestos);
  const destinos = compra ? DESTINOS_COMPRA : linea ? DESTINOS_CARGO.filter((d) => d.valor !== "Suplido") : DESTINOS_CARGO;
  const poner = (cambio: Partial<CargoEscrito>) => cambiar((antes) => antes.map((x) => (x.clave === c.clave ? { ...x, ...cambio } : x)));
  const escrito = c.concepto.trim();
  const deQuien = linea ? ` de ${linea.nombre}` : "";
  const cual = `${escrito || `el concepto ${n}`}${deQuien}`;
  const suIva = codigoIvaEfectivo(c.codigoIva || linea?.codigoIva || "", impuestos, ivaRegimen);
  const suma = control.cargo(c.clave);
  const suplido = c.destino === "Suplido";
  const conDetalle = !compra || c.destino !== "EnElPrecio";
  const elegibles = linea && !escrito && !c.valor.trim() ? guardados.filter((g) => g.destino !== "Suplido") : [];
  if (c.fijo) return <ConceptoFijo concepto={c} destino={destinos.find((d) => d.valor === c.destino)?.nombre ?? ""} compra={!!compra} />;
  return (
    <div className="linea-cargo">
      <input aria-label={escrito ? `Concepto de ${cual}` : `Concepto ${n}${deQuien}`} placeholder="Concepto" maxLength={200} autoFocus={!c.concepto && !c.porDefecto} value={c.concepto} onChange={(e) => poner({ concepto: e.target.value })} />
      <Elegir nombre={`Concepto adicional: ${cual}`} valor={c.esAbono ? "abono" : "cargo"} opciones={suplido ? SOLO_CARGO : CARGO_O_ABONO} onCambio={(v) => poner({ esAbono: v === "abono" })} />
      <input type="number" step="any" min={0} className="num" aria-label={`Valor de ${cual}`} placeholder="Valor" value={c.valor} onChange={(e) => poner({ valor: e.target.value })} />
      <Elegir<CalculoCargo> nombre={`Cálculo de ${cual}`} valor={c.calculo} opciones={suplido ? calculosEn(divisa).slice(0, 1) : calculosEn(divisa)} onCambio={(calculo) => poner({ calculo })} />
      <span className={`num suma${control.alDia ? "" : " calculando"}`}>{suma && dinero(suma.importe)}</span>
      <button type="button" className="btn small ghost" aria-label={`Quitar ${cual}`} onClick={() => cambiar((antes) => antes.filter((x) => x.clave !== c.clave))}>×</button>
      <div className="a-donde">
        {elegibles.length > 0 && (
          <select aria-label={`Concepto guardado para ${linea!.nombre}`} value="" onChange={(e) => {
            const elegido = elegibles[Number(e.target.value)];
            if (elegido) poner({ ...enOtroAmbito(cargoEscrito(elegido), c.deLinea, "", general), clave: c.clave });
          }}>
            <option value="">Concepto guardado</option>
            {elegibles.map((g, i) => <option key={i} value={i}>{elGuardado(g, divisa)}</option>)}
          </select>
        )}
        {!suplido && (
          <Elegir nombre={`Aplicación de ${cual}`} valor={c.deLinea ?? ""} onCambio={(clave) => poner(enOtroAmbito(c, clave || undefined, linea?.codigoIva ?? "", general))}
            opciones={[{ valor: "", nombre: TODO_EL_DOCUMENTO }, ...lineas.map((l, i) => ({ valor: l.clave, nombre: `Línea ${i + 1}${l.descripcion.trim() ? `: ${l.descripcion.trim()}` : ""}` }))]} />
        )}
        <Elegir<DestinoCargo> nombre={`Destino ${cual}`} valor={c.destino} opciones={destinos}
          onCambio={(destino) => { poner({ ...conDestino(destino), codigoIva: c.codigoIva || (linea ? "" : general) }); if (destino === "Suplido" || (compra && destino === "SoloCoste")) setAbierto(true); }} />
        {!linea && c.calculo === "Importe" && vaEnLaMercancia(c) && <Elegir<RepartoCargo> nombre={`Reparto de ${cual}`} valor={c.reparto} opciones={REPARTOS_CARGO} onCambio={(reparto) => poner({ reparto })} />}
        {c.calculo === "Porcentaje" && <Elegir<BaseCargo> nombre={`Base de cálculo de ${cual}`} valor={c.base} opciones={BASES_CARGO} onCambio={(base) => poner({ base })} />}
        {c.destino === "Aparte" && (ivaRegimen && suIva === ivaRegimen.codigo ? <span title={ivaRegimen.nombre}>{etiquetaCorta(ivaRegimen)}</span>
          : <SelectorIva corto valor={c.codigoIva} opciones={(compra ? impuestosDeCompra : impuestosDeVenta)(impuestos)} nombre={`IVA de ${cual}`} vacio={linea ? "Según línea" : compra ? "Según proveedor" : undefined} onCambio={(codigoIva) => poner({ codigoIva })} />)}
        {n > 1 && <button type="button" className="enlace" aria-label={`Subir ${cual}`} onClick={() => cambiar((antes) => subirCargo(antes, c.clave))}>Subir</button>}
        {conDetalle && (
          <button type="button" className="enlace" aria-expanded={abierto} aria-label={`${queSeDice(c, !!compra)} de ${cual}`} onClick={() => setAbierto(!abierto)}>
            {(!abierto && enFrase([...(suplido && c.justificante?.trim() ? [c.justificante.trim()] : []), ...partesDetalle(c, !!compra)])) || queSeDice(c, !!compra)}
          </button>
        )}
        {c.porDefecto && <span className="pill">Aplicación automática</span>}
      </div>
      {abierto && conDetalle && <CamposDetalleCargo id={c.clave} que={cual} valor={c} onCambio={poner} compra={!!compra} />}
    </div>
  );
}

/** Uno que ya no se cambia, porque se ha facturado o está repartido en lo recibido. */
function ConceptoFijo({ concepto: c, destino, compra }: { concepto: CargoEscrito; destino: string; compra: boolean }) {
  const { divisa } = useMonedaEnUso();
  const { dinero } = useDinero();
  return (
    <div className="linea-cargo fijo">
      <span>{c.concepto}</span>
      <span className="cuanto">{c.calculo !== "Importe" && cuantoEs({ ...c, valor: Number(c.valor) || 0 }, divisa)}</span>
      <span className="num suma">{c.fijo && dinero(c.fijo.importe)}</span>
      <div className="a-donde"><span>{[destino, ...partesDetalle(c, compra)].join(" · ")}</span><span className="pill">{c.fijo?.por}</span></div>
    </div>
  );
}

/** Los conceptos adicionales de todo el documento mientras se escribe, y cómo añadir más. */
export function CargosDocumento(p: ParaEscribir) {
  const { control: { lista, cambiar, enLaFactura, error, previstos }, compra, impuestos, guardados } = p;
  const { divisa } = useMonedaEnUso();
  const suyos = lista.filter((c) => !c.deLinea);
  return (
    <section className="cargos-documento" aria-label="Conceptos adicionales">
      {suyos.length > 0 && (
        <>
          <h3 className="seccion-ficha">Conceptos adicionales</h3>
          {suyos.map((c, i) => <Concepto key={c.clave} {...p} concepto={c} n={i + 1} />)}
        </>
      )}
      <div className="anadir-cargo">
        <button type="button" className="btn small ghost" onClick={() => cambiar((antes) => [...antes, compra ? compra.nuevo() : cargoNuevo(ivaGeneral(impuestos))])}>+ Añadir concepto adicional</button>
        {guardados.length > 0 && (
          <select aria-label="Añadir concepto guardado" value="" onChange={(e) => { const elegido = guardados[Number(e.target.value)]; if (elegido) cambiar((antes) => [...antes, cargoEscrito(elegido)]); }}>
            <option value="">+ Añadir concepto guardado</option>
            {guardados.map((g, i) => <option key={i} value={i}>{elGuardado(g, divisa)}</option>)}
          </select>
        )}
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {previstos?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      <EnLaFactura cargos={enLaFactura} />
    </section>
  );
}

/** Los conceptos adicionales de una sola línea mientras se escribe, debajo de ella. */
export function ConceptosDeLinea({ linea, columnas, ...p }: ParaEscribir & { linea: { clave: string; nombre: string; codigoIva: string }; columnas: number }) {
  const suyos = p.control.lista.filter((c) => c.deLinea === linea.clave);
  return suyos.length === 0 ? null : (
    <tr className="conceptos-linea">
      <td colSpan={columnas}>
        <div role="group" aria-label={`Conceptos adicionales de ${linea.nombre}`}>{suyos.map((c, i) => <Concepto key={c.clave} {...p} concepto={c} n={i + 1} linea={linea} />)}</div>
      </td>
    </tr>
  );
}

/** Un concepto adicional de una línea que ya no se cambia. */
export interface ConceptoPuesto { concepto: string; impuesto: string; importe: number; detalle?: string }
/**
 * Los que van aparte, de los de un documento guardado que son de esa línea.
 * @param tipoDe Cómo se escribe un impuesto del que no se guardó el porcentaje.
 */
export const puestosEnLinea = (cargos: CargoVenta[] | null | undefined, lineaId: string | undefined, tipoDe: (codigo: string) => string = (codigo) => codigo, compra = false): ConceptoPuesto[] => vanAparte(cargos).filter((c) => !!c.lineaId && c.lineaId === lineaId).map((c) => ({
  concepto: enTotales(c), impuesto: c.porcentajeIva === null || c.porcentajeIva === undefined ? tipoDe(c.codigoIva) : etiquetaCorta({ codigo: c.codigoIva, porcentaje: c.porcentajeIva }), importe: c.importe, detalle: enFrase(partesDetalle(c, compra)),
}));
/**
 * Debajo de su línea, con su impuesto y lo que suma cada uno.
 * @param columnas Las de la tabla.
 * @param detras Las que hay después de la base.
 */
export function FilasConceptos({ conceptos, columnas, detras = 0 }: { conceptos: ConceptoPuesto[]; columnas: number; detras?: number }) {
  const { dinero } = useDinero();
  return (
    <>
      {conceptos.map((c, i) => (
        <tr key={i} className="concepto-linea">
          <td colSpan={columnas - detras - 2}>{c.concepto}{c.detalle && <span className="dato-menor">{c.detalle}</span>}</td>
          <td data-titulo="Impuesto">{c.impuesto}</td>
          <td data-titulo="Base" className="num">{dinero(c.importe)}</td>
          {detras > 0 && <td colSpan={detras} />}
        </tr>
      ))}
    </>
  );
}

/** Los que van aparte y se aplican siempre no están en el documento: los pone la factura. */
export function EnLaFactura({ cargos }: { cargos: DatosCargo[] }) {
  const { divisa } = useMonedaEnUso();
  return cargos.length === 0 ? null : <p className="nota-totales" role="note">Se {cargos.length === 1 ? "añade" : "añaden"} al facturar: {cargos.map((c) => `${c.concepto} (${cuantoEs(c, divisa)})`).join(", ")}.</p>;
}

/**
 * Lo que los cargos y abonos le hacen a una línea: en cuánto se queda su precio y lo que suman a su coste.
 * @param precio Donde ya se lee el precio con ellos no hace falta: solo se dice lo que lleva.
 * @param costeDeEntrada Al comprar, lo que cuesta cada unidad con todo.
 */
export function NotaCargos({ precio, cargos, costeDeEntrada }: { precio?: number | null; cargos: CargoDeLinea[] | undefined; costeDeEntrada?: number }) {
  const { unitario } = useDinero();
  const suman = (alPrecio: boolean) => (cargos ?? []).filter((c) => (c.destino === "EnElPrecio") === alPrecio && c.porUnidad !== 0);
  const conSigno = (n: number) => `${n < 0 ? "" : "+"}${unitario(n)}`;
  const [enPrecio, coste] = [suman(true), suman(false)];
  if (enPrecio.length + coste.length === 0) return null;
  const enumerados = (lista: CargoDeLinea[]) => lista.map((c) => `${c.concepto} ${conSigno(c.porUnidad)}${c.acreedor ? ` para ${c.acreedor.nombre}` : ""}`).join(" y ");
  const suCoste = costeDeEntrada === undefined ? "Coste añadido" : `Coste de entrada ${unitario(costeDeEntrada)}`;
  if (precio === undefined) return <span className="nota-cargos">{[enPrecio.length > 0 && `Incluye ${enumerados(enPrecio)}`, coste.length > 0 && `${suCoste}: ${enumerados(coste)}`].filter(Boolean).join(". ")}</span>;
  return (
    <span className="nota-cargos">
      {enPrecio.length > 0 && precio !== null && <>Precio final <strong>{unitario(precio)}</strong>: {enumerados(enPrecio)}. </>}
      {coste.length > 0 && <>{suCoste}: {enumerados(coste)}.</>}
    </span>
  );
}

/** Dónde han ido los cargos y abonos de un documento que no se ven en sus líneas: en el precio de la mercancía o solo en su coste. Y lo que tienen de puertas adentro. */
export function ResumenCargos({ cargos, compra = false }: { cargos: CargoVenta[] | null | undefined; compra?: boolean }) {
  const { divisa } = useMonedaEnUso();
  // Los de una línea se ven en ella.
  const de = (destino: DestinoCargo) => delDocumento(cargos).filter((c) => c.destino === destino);
  const [enPrecio, coste] = [de("EnElPrecio"), de("SoloCoste")];
  const conDetalle = (cargos ?? []).filter((c) => !(c.lineaId && c.destino === "Aparte") && partesDetalle(c, compra).length > 0);
  return (
    <>
      {enPrecio.length > 0 && <p className="nota-totales" role="note">Incluido en los precios: {enumerarCargos(enPrecio, divisa)}.</p>}
      {coste.length > 0 && <p className="nota-totales" role="note">{compra ? "Coste de terceros" : "Solo coste, sin repercutir"}: {enumerarCargos(coste, divisa)}.</p>}
      {conDetalle.length > 0 && <p className="nota-totales" role="note">Datos internos: {conDetalle.map((c) => `${c.concepto}, ${partesDetalle(c, compra).join(", ")}`).join("; ")}.</p>}
    </>
  );
}

/** Los totales de un documento con conceptos aparte: lo que suman las líneas con los suyos, cada uno de los del documento y lo que se diga después. */
export function FilasAparte({ cargos, neto }: { cargos: CargoVenta[] | null | undefined; neto: number }) {
  const { dinero } = useDinero();
  const [todos, aparte] = [vanAparte(cargos), vanAparte(delDocumento(cargos))];
  return aparte.length === 0 ? null : (
    <>
      <TotalDocumento etiqueta="Suma de las líneas" valor={dinero(todos.filter((c) => c.lineaId).reduce((suma, c) => suma + c.importe, neto))} />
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
