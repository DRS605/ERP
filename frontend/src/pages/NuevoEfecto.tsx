import { useMemo, useState } from "react";
import { useCuentasPropias } from "../components/CobroDeFactura";
import { EfectosNuevos } from "../components/EfectosNuevos";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { SelectorVencimientos } from "../components/SelectorVencimientos";
import { TotalDocumento } from "../components/TotalDocumento";
import { api } from "../lib/cliente";
import { cuerpoEfecto, efectoEscrito, faltaEnEfectos, lineasPreparadas, prepararEfecto, RUTA_EFECTOS, sumaDe, type Efecto, type EfectoEscrito } from "../lib/efectos";
import { eur, fecha as dia } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { esEuro } from "../lib/moneda";
import { claveLinea, partidaDe, rutaDeDocumento, type LineaCartera, type PartidaNueva, type SentidoCartera } from "../lib/operaciones";
import { redondear } from "../lib/redondeo";

const ultimoDe = (partidas: PartidaNueva[]) => partidas.map((p) => p.linea.vence).concat(hoyIso()).sort().slice(-1)[0];
/** Los de otra moneda se cobran y se pagan por banco. */
const enEuros = (l: LineaCartera) => esEuro(l.divisa);

/** Registra los pagarés, los cheques o las letras con los que paga un cliente, o la empresa a un proveedor: los vencimientos que documentan y los datos de cada uno. */
export function NuevoEfecto({ sentido, onCerrar, onHechos }: { sentido: SentidoCartera; onCerrar: () => void; onHechos: (efectos: Efecto[]) => void }) {
  const compra = sentido === "Pago";
  const cuentas = useCuentasPropias(true);
  const [partidas, setPartidas] = useState<PartidaNueva[]>(() => lineasPreparadas(sentido).filter(enEuros).map(partidaDe));
  const total = sumaDe(partidas);
  const [efectos, setEfectos] = useState<EfectoEscrito[]>(() => [efectoEscrito({ vencimiento: ultimoDe(partidas), importe: total > 0 ? String(total) : "" })]);
  const [fecha, setFecha] = useState(hoyIso());
  const [suCuenta, setSuCuenta] = useState<string | null>(null);
  const [form, setForm] = useState({ entidad: "", iban: "", aLaOrden: true, cruzado: false, notas: "" });
  const [anadiendo, setAnadiendo] = useState(false);
  const campo = (nombre: "entidad" | "iban" | "notas") => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [nombre]: e.target.value }));
  const tercero = partidas[0]?.linea;
  const deLosDocumentos = [...new Set(partidas.map((p) => p.linea.cuentaBancariaId))];
  const cuenta = suCuenta ?? cuentas.find((c) => deLosDocumentos.length === 1 && c.id === deLosDocumentos[0])?.id ?? cuentas.find((c) => c.predeterminada)?.id ?? "";
  const incluidos = useMemo(() => new Set(partidas.map((p) => claveLinea(p.linea))), [partidas]);
  const escritos = sumaDe(efectos);

  /** Con un solo documento, su importe y su vencimiento siguen a los de los vencimientos mientras no se cambien. */
  function cambiarPartidas(nuevas: PartidaNueva[]) {
    const [antes, ahora] = [ultimoDe(partidas), sumaDe(nuevas)];
    setPartidas(nuevas);
    setEfectos((l) => (l.length !== 1 ? l : [{
      ...l[0], importe: l[0].importe === "" || Number(l[0].importe) === total ? (ahora > 0 ? String(ahora) : "") : l[0].importe, vencimiento: l[0].vencimiento === antes ? ultimoDe(nuevas) : l[0].vencimiento,
    }]));
  }

  async function registrar() {
    if (partidas.length === 0) throw new ErrorFicha("Añade al menos un vencimiento.", "datos");
    if (partidas.some((p) => !Number(p.importe))) throw new ErrorFicha("Indica el importe de cada vencimiento.", "datos");
    const falta = faltaEnEfectos(efectos, total);
    if (falta) throw new ErrorFicha(falta, "datos");
    const comun = { entidad: compra ? null : form.entidad.trim() || null, iban: compra ? null : form.iban.trim() || null, aLaOrden: form.aLaOrden, cruzado: form.cruzado };
    const hechos = await api.post<Efecto[]>(RUTA_EFECTOS, {
      sentido, fecha: fecha || null, cuentaBancariaId: cuenta || null, notas: form.notas.trim() || null, efectos: efectos.map((e) => ({ ...cuerpoEfecto(e), ...comun })),
      vencimientos: partidas.map((p) => ({ tipo: p.linea.tipo, documentoId: p.linea.documentoId, numero: p.linea.vencimiento ?? 1, importe: Number(p.importe) })),
    });
    prepararEfecto(sentido, []);
    onHechos(hechos);
  }

  const datos = (
    <>
      <h3 className="seccion-ficha">Vencimientos</h3>
      {partidas.length === 0 ? <p className="vacio-ficha">Sin vencimientos.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Vencimientos">
            <thead><tr><th>Documento</th><th>Vencimiento</th><th className="num">Pendiente</th><th className="num">Importe</th><th aria-label="Acciones" /></tr></thead>
            <tbody>
              {partidas.map((p) => {
                const [l, ruta] = [p.linea, rutaDeDocumento(p.linea)];
                const cual = `${l.numero}${l.plazos > 1 ? `, plazo ${l.vencimiento}` : ""}`;
                return (
                  <tr key={claveLinea(l)}>
                    <td data-titulo="Documento"><div>{ruta ? <Enlace a={ruta} className="mono entero">{l.numero}</Enlace> : <span className="mono entero">{l.numero}</span>}{l.concepto && compra && <span className="dato-menor">{l.concepto}</span>}</div></td>
                    <td data-titulo="Vencimiento"><div>{dia(l.vence)}{l.plazos > 1 && <span className="dato-menor">Plazo {l.vencimiento} de {l.plazos}</span>}</div></td>
                    <td data-titulo="Pendiente" className="num">{eur(l.pendiente)}</td>
                    <td data-titulo="Importe" className="num">
                      <input className="num" aria-label={`Importe de ${cual}`} type="number" step="0.01" value={p.importe} onChange={(e) => cambiarPartidas(partidas.map((x) => (x === p ? { ...p, importe: e.target.value } : x)))} />
                    </td>
                    <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar ${cual}`} onClick={() => cambiarPartidas(partidas.filter((x) => x !== p))}>✕</button></td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <p className="botones-lineas"><button type="button" className="btn small secondary" onClick={() => setAnadiendo(true)}>+ Añadir vencimientos</button></p>
      <h3 className="seccion-ficha">Documentos de pago</h3>
      <EfectosNuevos efectos={efectos} total={total} onCambio={setEfectos} />
      <div className="rejilla">
        <Campo etiqueta={compra ? "Fecha de emisión" : "Fecha de recepción"} id="ef_fecha"><input id="ef_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        {cuentas.length > 0 && (
          <Campo etiqueta={compra ? "Cuenta de cargo" : "Cuenta de ingreso"} id="ef_cuenta">
            <select id="ef_cuenta" value={cuenta} onChange={(e) => setSuCuenta(e.target.value)}><option value="">Sin asignar</option>{cuentas.map((c) => <option key={c.id} value={c.id}>{c.alias}</option>)}</select>
          </Campo>
        )}
        {!compra && <Campo etiqueta="Entidad" id="ef_entidad"><input id="ef_entidad" maxLength={100} value={form.entidad} onChange={campo("entidad")} /></Campo>}
        {!compra && <Campo etiqueta="IBAN del librador" id="ef_iban" ancho={4}><input id="ef_iban" className="mono" maxLength={42} value={form.iban} onChange={campo("iban")} /></Campo>}
        <div className="campo-entero casillas-efecto">
          <label className="casilla"><input type="checkbox" checked={form.aLaOrden} onChange={(e) => setForm((f) => ({ ...f, aLaOrden: e.target.checked }))} /> A la orden</label>
          {efectos.some((e) => e.clase === "Cheque") && <label className="casilla"><input type="checkbox" checked={form.cruzado} onChange={(e) => setForm((f) => ({ ...f, cruzado: e.target.checked }))} /> Cheque cruzado</label>}
        </div>
        <Campo etiqueta="Observaciones" id="ef_notas" ancho={6}><textarea id="ef_notas" rows={2} maxLength={500} value={form.notas} onChange={campo("notas")} /></Campo>
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta={partidas.length === 1 ? "1 vencimiento" : `${partidas.length} vencimientos`} valor={eur(total)} />
        {escritos !== total && <TotalDocumento etiqueta="Diferencia" valor={eur(redondear(total - escritos))} />}
        <TotalDocumento etiqueta={efectos.length === 1 ? "1 documento" : `${efectos.length} documentos`} valor={eur(escritos)} fuerte />
      </div>
    </>
  );
  return (
    <>
      <Ficha titulo={compra ? "Nuevo pagaré o cheque emitido" : "Nuevo pagaré o cheque recibido"} textoGuardar="Registrar" onGuardar={registrar} onCerrar={onCerrar} subtitulo={tercero && <strong>{tercero.tercero}</strong>}
        pestanas={[{ id: "datos", titulo: "Datos", contenido: datos }]} />
      {anadiendo && (
        <SelectorVencimientos sentido={sentido} tercero={tercero?.terceroId ? { id: tercero.terceroId, nombre: tercero.tercero } : null} incluidos={incluidos} admite={enEuros} onCerrar={() => setAnadiendo(false)}
          onElegir={(nuevas) => { cambiarPartidas([...partidas, ...nuevas.map(partidaDe)]); setAnadiendo(false); }} />
      )}
    </>
  );
}
