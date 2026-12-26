import { useState } from "react";
import { api } from "../lib/cliente";
import { cuerpoEfecto, deEfecto, efectoEscrito, faltaEnEfectos, fechaPropuesta, MOTIVOS_DEVOLUCION, RUTA_EFECTOS, sumaDe, type Efecto } from "../lib/efectos";
import { eur, fecha as dia } from "../lib/format";
import { hoyIso, masDias } from "../lib/hoy";
import { redondear } from "../lib/redondeo";
import { ivaIncluido } from "../lib/remesas";
import { useCuentasPropias } from "./CobroDeFactura";
import { FacturaDeLaEntidad } from "./DialogosRemesa";
import { EfectosNuevos } from "./EfectosNuevos";
import { Campo } from "./Ficha";
import { Modal } from "./Modal";
import { TotalDocumento } from "./TotalDocumento";

const num = (s: string) => Number(s) || 0;
const deImporte = (n: number) => (n > 0 ? String(n) : "");
const titulo = (que: string, efectos: Efecto[]) => (efectos.length === 1 ? `${que} ${deEfecto(efectos[0])}` : `${que} de ${efectos.length} efectos`);

interface Props { efectos: Efecto[]; onCerrar: () => void; onHecho: (efectos: Efecto[]) => void }

/** El cobro de unos efectos recibidos o el cargo de unos emitidos. */
export function LiquidarEfectos({ efectos, onCerrar, onHecho }: Props) {
  const compra = efectos[0].sentido === "Pago";
  const cuentas = useCuentasPropias(true);
  // Cada uno en su vencimiento, o todos el día en que los abona o los carga el banco.
  const fechas = [...new Set(efectos.map(fechaPropuesta))];
  const [criterio, setCriterio] = useState<"vencimiento" | "unica">(fechas.length > 1 ? "vencimiento" : "unica");
  const [fecha, setFecha] = useState(fechas.length === 1 ? fechas[0] : hoyIso());
  const suyas = [...new Set(efectos.map((e) => e.cuentaBancariaId))];
  const [suCuenta, setSuCuenta] = useState<string | null>(null);
  const cuenta = suCuenta ?? (suyas.length > 1 ? "" : suyas[0] ?? cuentas.find((c) => c.predeterminada)?.id ?? "");
  const [comisiones, setComisiones] = useState("");
  const [iva, setIva] = useState("");
  const [factura, setFactura] = useState("");
  const nominal = sumaDe(efectos);
  const gastos = redondear(num(comisiones) + num(iva));
  async function registrar() {
    if (criterio === "unica" && !fecha) throw new Error("Indica la fecha.");
    if (num(iva) > 0 && !factura.trim()) throw new Error("Indica el número de la factura de la entidad.");
    onHecho(await api.post<Efecto[]>(`${RUTA_EFECTOS}/liquidar`, {
      efectos: efectos.map((e) => e.id), fecha: criterio === "unica" ? fecha : null, cuentaBancariaId: cuenta || null,
      gastos: gastos > 0 ? { comisiones: num(comisiones), iva: num(iva), numeroFactura: factura.trim() || null } : null,
    }));
  }
  return (
    <Modal titulo={titulo(compra ? "Cargo" : "Cobro", efectos)} ancho={660} textoGuardar={compra ? "Registrar cargo" : "Registrar cobro"} onGuardar={registrar} onCerrar={onCerrar}>
      <div className="rejilla">
        {fechas.length > 1 && (
          <Campo etiqueta="Fecha de cada uno" id="le_criterio" ancho={2}>
            <select id="le_criterio" value={criterio} onChange={(e) => setCriterio(e.target.value as typeof criterio)}><option value="vencimiento">Según vencimiento</option><option value="unica">Fecha única</option></select>
          </Campo>
        )}
        {criterio === "unica" && <Campo etiqueta={compra ? "Fecha de cargo" : "Fecha de abono"} id="le_fecha" ancho={2}><input id="le_fecha" type="date" value={fecha} max={hoyIso()} onChange={(e) => setFecha(e.target.value)} /></Campo>}
        <Campo etiqueta="Cuenta bancaria" id="le_cuenta" ancho={2}>
          <select id="le_cuenta" value={cuenta} onChange={(e) => setSuCuenta(e.target.value)}><option value="">{suyas.length > 1 ? "Según efecto" : "Sin asignar"}</option>{cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}</select>
        </Campo>
        <Campo etiqueta="Comisiones (€)" id="le_comisiones" ancho={2}><input id="le_comisiones" type="number" min="0" step="0.01" value={comisiones} onChange={(e) => setComisiones(e.target.value)} /></Campo>
        <FacturaDeLaEntidad id="le" iva={iva} factura={factura} conFicha={efectos[0].entidadConFicha ?? true} onIva={setIva} onFactura={setFactura} />
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta={efectos.length === 1 ? efectos[0].nombre : `${efectos.length} efectos`} valor={eur(nominal)} />
        {gastos > 0 && <TotalDocumento etiqueta="Comisiones" valor={eur(compra ? gastos : -gastos)} />}
        <TotalDocumento etiqueta={compra ? "Cargo en cuenta" : "Abono en cuenta"} valor={eur(compra ? redondear(nominal + gastos) : redondear(nominal - gastos))} fuerte />
      </div>
    </Modal>
  );
}

/** Los que devuelve el banco o no atiende quien los firma, con el motivo y los gastos de cada uno. */
export function DevolverEfectos({ efectos, onCerrar, onHecho }: Props) {
  const compra = efectos[0].sentido === "Pago";
  const [fecha, setFecha] = useState(hoyIso());
  const [filas, setFilas] = useState(() => efectos.map((e) => ({ efecto: e, motivo: MOTIVOS_DEVOLUCION[0], otro: "", gastos: compra ? "" : deImporte(e.gastosPropuestos ?? 0) })));
  const [suIva, setSuIva] = useState<string | null>(null);
  const [factura, setFactura] = useState("");
  const [repercutir, setRepercutir] = useState(false);
  const poner = (id: string, cambio: Partial<(typeof filas)[number]>) => setFilas((l) => l.map((f) => (f.efecto.id === id ? { ...f, ...cambio } : f)));
  const gastos = redondear(filas.reduce((t, f) => t + num(f.gastos), 0));
  const iva = suIva ?? deImporte(ivaIncluido(gastos, efectos[0].ivaComisiones ?? null));
  // Solo se devuelve el dinero de los que ya habían pasado por la cuenta.
  const cobrados = sumaDe(efectos.filter((e) => e.estado === "Liquidado"));
  const cargo = redondear(cobrados + (compra ? -gastos : gastos));
  async function registrar() {
    if (!fecha) throw new Error("Indica la fecha.");
    if (gastos > 0 && num(iva) > 0 && !factura.trim()) throw new Error("Indica el número de la factura de la entidad.");
    onHecho(await api.post<Efecto[]>(`${RUTA_EFECTOS}/devolver`, {
      efectos: filas.map((f) => ({ id: f.efecto.id, motivo: (f.motivo || f.otro).trim() || null, gastos: num(f.gastos) })), fecha, iva: gastos > 0 ? num(iva) : 0, numeroFactura: factura.trim() || null,
      repercutir: repercutir && gastos > 0,
    }));
  }
  return (
    <Modal titulo={titulo("Devolución", efectos)} ancho={900} textoGuardar="Registrar devolución" onGuardar={registrar} onCerrar={onCerrar}>
      <div className="rejilla">
        <Campo etiqueta="Fecha de la devolución" id="de_fecha" ancho={2}><input id="de_fecha" type="date" value={fecha} max={hoyIso()} onChange={(e) => setFecha(e.target.value)} /></Campo>
        {gastos > 0 && <FacturaDeLaEntidad id="de" iva={iva} factura={factura} conFicha={efectos[0].entidadConFicha ?? true} onIva={setSuIva} onFactura={setFactura} />}
      </div>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Efectos devueltos">
          <thead><tr><th>Efecto</th><th>{compra ? "Proveedor" : "Cliente"}</th><th className="num">Importe</th><th>Motivo</th><th className="num">Gastos (€)</th></tr></thead>
          <tbody>
            {filas.map(({ efecto: e, motivo, otro, gastos: suyos }) => (
              <tr key={e.id}>
                <td data-titulo="Efecto"><span className="entero">{e.nombre}</span></td><td data-titulo={compra ? "Proveedor" : "Cliente"}>{e.tercero}</td><td data-titulo="Importe" className="num">{eur(e.importe)}</td>
                <td data-titulo="Motivo">
                  <div>
                    <select aria-label={`Motivo de ${e.nombre}`} value={motivo} onChange={(x) => poner(e.id, { motivo: x.target.value, otro: "" })}><option value="">Otro motivo</option>{MOTIVOS_DEVOLUCION.map((m) => <option key={m}>{m}</option>)}</select>
                    {!motivo && <input aria-label={`Otro motivo de ${e.nombre}`} maxLength={200} value={otro} onChange={(x) => poner(e.id, { otro: x.target.value })} />}
                  </div>
                </td>
                <td data-titulo="Gastos" className="num"><input className="num" aria-label={`Gastos de ${e.nombre}`} type="number" min="0" step="0.01" value={suyos} onChange={(x) => poner(e.id, { gastos: x.target.value })} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {gastos > 0 && !compra && <label className="casilla"><input type="checkbox" checked={repercutir} onChange={(e) => setRepercutir(e.target.checked)} /> Reclamar los gastos al cliente</label>}
      <div className="totales-documento">
        {cobrados > 0 && <TotalDocumento etiqueta={compra ? "Cargos devueltos" : "Cobros devueltos"} valor={eur(cobrados)} />}
        {gastos > 0 && <TotalDocumento etiqueta="Gastos de devolución" valor={eur(gastos)} />}
        <TotalDocumento etiqueta={compra && cargo >= 0 ? "Abono en cuenta" : "Cargo en cuenta"} valor={eur(Math.abs(cargo))} fuerte />
      </div>
    </Modal>
  );
}

/** Sustituye unos efectos por otros con vencimientos nuevos, con los intereses del aplazamiento. */
export function RenovarEfectos({ efectos, onCerrar, onHecho }: Props) {
  const nominal = sumaDe(efectos);
  const [intereses, setIntereses] = useState("");
  const [fecha, setFecha] = useState(hoyIso());
  const [nuevos, setNuevos] = useState(() => {
    const ultimo = efectos.map((e) => e.vencimiento).concat(hoyIso()).sort().slice(-1)[0];
    return [efectoEscrito({ clase: efectos[0].clase, vencimiento: masDias(ultimo, 30), importe: String(nominal) })];
  });
  const total = redondear(nominal + num(intereses));
  /** Con un solo documento, los intereses se le suman. */
  function ponerIntereses(valor: string) {
    setIntereses(valor);
    if (nuevos.length === 1 && Number(nuevos[0].importe) === total) setNuevos([{ ...nuevos[0], importe: String(redondear(nominal + num(valor))) }]);
  }
  async function renovar() {
    const falta = faltaEnEfectos(nuevos, total);
    if (falta) throw new Error(falta);
    onHecho(await api.post<Efecto[]>(`${RUTA_EFECTOS}/renovar`, { efectos: efectos.map((e) => e.id), nuevos: nuevos.map((e) => ({ ...cuerpoEfecto(e), aLaOrden: efectos[0].aLaOrden, entidad: efectos[0].entidad, iban: efectos[0].iban })), intereses: num(intereses), fecha: fecha || null }));
  }
  return (
    <Modal titulo={titulo("Renovación", efectos)} ancho={820} textoGuardar="Renovar" onGuardar={renovar} onCerrar={onCerrar}>
      {efectos.length > 1 && <ul className="lista-renovados">{efectos.map((e) => <li key={e.id}>{e.nombre}, {dia(e.vencimiento)}: {eur(e.importe)}</li>)}</ul>}
      <div className="rejilla">
        <Campo etiqueta="Fecha de la renovación" id="rn_fecha" ancho={2}><input id="rn_fecha" type="date" value={fecha} max={hoyIso()} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Intereses (€)" id="rn_intereses" ancho={2}><input id="rn_intereses" type="number" min="0" step="0.01" value={intereses} onChange={(e) => ponerIntereses(e.target.value)} /></Campo>
      </div>
      <EfectosNuevos efectos={nuevos} total={total} onCambio={setNuevos} />
      <div className="totales-documento">
        <TotalDocumento etiqueta={efectos.length === 1 ? efectos[0].nombre : `${efectos.length} efectos`} valor={eur(nominal)} />
        {num(intereses) > 0 && <TotalDocumento etiqueta="Intereses" valor={eur(num(intereses))} />}
        {sumaDe(nuevos) !== total && <TotalDocumento etiqueta="Diferencia" valor={eur(redondear(total - sumaDe(nuevos)))} />}
        <TotalDocumento etiqueta="Total" valor={eur(total)} fuerte />
      </div>
    </Modal>
  );
}
