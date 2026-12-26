import { useEffect, useMemo, useState } from "react";
import { useLugar } from "../components/CampoLugar";
import { ConceptosOperacion, useConceptosOfrecidos } from "../components/ConceptosOperacion";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { METODOS_COBRO, metodoDeMedio } from "../components/RegistrarCobro";
import { SelectorVencimientos } from "../components/SelectorVencimientos";
import { useCampoSerie } from "../components/SelectorSerie";
import { TotalDocumento } from "../components/TotalDocumento";
import { ApiError } from "../lib/api";
import { api } from "../lib/cliente";
import { eur, fecha as dia } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { dineroEn, esEuro, leerCambio, simboloDe } from "../lib/moneda";
import {
  cargosNetos, claveLinea, cuerpoConceptos, cuerpoPartida, eurosDe, importeNeto, partidaDe, RUTA_OPERACIONES, rutaDeDocumento, type ConceptoNuevo, type LineaCartera, type Operacion, type PartidaNueva, type SentidoCartera,
} from "../lib/operaciones";
import { redondear } from "../lib/redondeo";

interface Props {
  sentido: SentidoCartera;
  /** Los vencimientos con los que se abre. */
  lineas: LineaCartera[];
  onCerrar: () => void;
  onHecho: (o: Operacion) => void;
}

/** Un cobro o un pago nuevo: uno o varios vencimientos, enteros o en parte, con sus gastos y ajustes y la cuenta por la que pasa el dinero. */
export function NuevaOperacion({ sentido, lineas, onCerrar, onHecho }: Props) {
  const compra = sentido === "Pago";
  const [partidas, setPartidas] = useState<PartidaNueva[]>(() => lineas.map(partidaDe));
  const [conceptos, setConceptos] = useState<ConceptoNuevo[]>([]);
  const [fecha, setFecha] = useState(hoyIso());
  const [suMedio, setSuMedio] = useState<string | null>(null);
  const [referencia, setReferencia] = useState("");
  const [notas, setNotas] = useState("");
  const [anadiendo, setAnadiendo] = useState(false);
  const [porEuro, setPorEuro] = useState<Record<string, number | null | undefined>>({});
  const ofrecidos = useConceptosOfrecidos();

  // El medio y la cuenta de los documentos, si coinciden en todos.
  const unico = <T,>(valores: (T | null)[]) => { const v = [...new Set(valores)]; return v.length === 1 ? v[0] : null; };
  const medio = suMedio ?? metodoDeMedio(unico(partidas.map((p) => p.linea.medio)) ?? undefined);
  const lugar = useLugar({ id: "op_lugar", medio, cuentaId: unico(partidas.map((p) => p.linea.cuentaBancariaId)) });

  // Los euros de lo que va en otra moneda se proponen al cambio de ese día.
  const divisas = useMemo(() => [...new Set(partidas.map((p) => p.linea.divisa).filter((d) => !esEuro(d)))].sort().join(","), [partidas]);
  useEffect(() => {
    let vigente = true;
    setPorEuro({});
    for (const d of divisas ? divisas.split(",") : []) void leerCambio(d, fecha).then((c) => vigente && setPorEuro((antes) => ({ ...antes, [d]: c?.porEuro ?? null })));
    return () => { vigente = false; };
  }, [divisas, fecha]);

  const poner = (clave: string, cambio: Partial<PartidaNueva>) => setPartidas((l) => l.map((p) => (claveLinea(p.linea) === clave ? { ...p, ...cambio } : p)));
  const euros = partidas.map((p) => eurosDe(p, porEuro));
  const deDocumentos = redondear(euros.reduce<number>((t, e) => t + (e ?? 0), 0));
  const cargos = cargosNetos(conceptos);
  const neto = importeNeto(sentido, deDocumentos, cargos);
  const terceros = [...new Map(partidas.filter((p) => p.linea.terceroId).map((p) => [p.linea.terceroId!, p.linea.tercero]))];
  const { serie, campo: campoSerie } = useCampoSerie("op_serie", sentido, {});
  const incluidos = useMemo(() => new Set(partidas.map((p) => claveLinea(p.linea))), [partidas]);
  const nombre = compra ? (neto < 0 ? "Reembolso" : "Pago") : neto < 0 ? "Devolución" : "Cobro";

  async function registrar() {
    if (partidas.length === 0) throw new ErrorFicha("Añade al menos un vencimiento.", "vencimientos");
    if (partidas.some((p) => !Number(p.importe))) throw new ErrorFicha("Indica el importe de cada vencimiento.", "vencimientos");
    if (euros.some((e) => e === null)) throw new ErrorFicha("Indica el importe en euros de los vencimientos en otra moneda.", "vencimientos");
    if (conceptos.some((c) => !c.concepto || !(Number(c.importe) > 0))) throw new ErrorFicha("Indica el concepto y el importe de cada gasto o ajuste.", "gastos");
    try {
      onHecho(await api.post<Operacion>(RUTA_OPERACIONES, {
        tipo: sentido, fecha: fecha || null, ...lugar.cuerpo, medio, referencia: referencia.trim() || null, notas: notas.trim() || null, serie,
        partidas: partidas.map((p) => cuerpoPartida(p, porEuro)), conceptos: cuerpoConceptos(conceptos),
      }));
    } catch (e) {
      const gastos = e instanceof ApiError && /concepto|gastos_en_caja/.test(e.codigo ?? "");
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo registrar.", gastos ? "gastos" : "vencimientos");
    }
  }

  const conDivisa = divisas !== "";
  const resumen = (partidas.length > 0 || conceptos.length > 0) && (
    <div className="totales-documento">
      <TotalDocumento etiqueta={partidas.length === 1 ? "1 vencimiento" : `${partidas.length} vencimientos`} valor={eur(deDocumentos)} />
      {cargos !== 0 && <TotalDocumento etiqueta="Gastos y ajustes" valor={eur(compra ? cargos : -cargos)} />}
      <TotalDocumento etiqueta={nombre} valor={eur(Math.abs(neto))} fuerte />
    </div>
  );
  const vencimientos = (
    <>
      <div className="rejilla">
        <Campo etiqueta="Fecha" id="op_fecha"><input id="op_fecha" type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} /></Campo>
        <Campo etiqueta="Medio de pago" id="op_medio">
          <select id="op_medio" value={medio} onChange={(e) => setSuMedio(e.target.value)}>{METODOS_COBRO.map((m) => <option key={m.valor} value={m.valor}>{m.nombre}</option>)}</select>
        </Campo>
        {lugar.campo}
        <Campo etiqueta="Referencia" id="op_ref" ancho={4}><input id="op_ref" maxLength={100} value={referencia} onChange={(e) => setReferencia(e.target.value)} /></Campo>
        {campoSerie}
      </div>
      <h3 className="seccion-ficha">Vencimientos</h3>
      {partidas.length === 0 ? <p className="vacio-ficha">Sin vencimientos.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas" aria-label="Vencimientos">
            <thead>
              <tr>
                <th>Documento</th>{terceros.length > 1 && <th>{compra ? "Proveedor" : "Cliente"}</th>}<th>Vencimiento</th><th className="num">Pendiente</th><th className="num">Importe</th>
                {conDivisa && <th className="num">{(compra ? "Salida" : "Entrada") + " en banco (€)"}</th>}<th aria-label="Acciones" />
              </tr>
            </thead>
            <tbody>
              {partidas.map((p, i) => {
                const l = p.linea;
                const [clave, ruta, suyo] = [claveLinea(l), rutaDeDocumento(l), esEuro(l.divisa)];
                const cual = `${l.numero}${l.plazos > 1 ? `, plazo ${l.vencimiento}` : ""}`;
                return (
                  <tr key={clave}>
                    <td data-titulo="Documento"><div>{ruta ? <Enlace a={ruta} className="mono entero">{l.numero}</Enlace> : <span className="mono entero">{l.numero}</span>}{l.concepto && compra && <span className="dato-menor">{l.concepto}</span>}</div></td>
                    {terceros.length > 1 && <td data-titulo={compra ? "Proveedor" : "Cliente"}>{l.tercero}</td>}
                    <td data-titulo="Vencimiento"><div>{dia(l.vence)}{l.plazos > 1 && <span className="dato-menor">Plazo {l.vencimiento} de {l.plazos}</span>}</div></td>
                    <td data-titulo="Pendiente" className="num">{suyo ? eur(l.pendiente) : dineroEn(l.divisa).dinero(l.pendienteDivisa ?? 0)}</td>
                    <td data-titulo="Importe" className="num"><span className="entero"><input className="num" aria-label={`Importe de ${cual}`} type="number" step="0.01" value={p.importe} onChange={(e) => poner(clave, { importe: e.target.value })} /> {simboloDe(l.divisa)}</span></td>
                    {conDivisa && <td data-titulo="En banco" className="num">{suyo ? eur(euros[i] ?? 0) : <input className="num" aria-label={`Euros en banco de ${cual}`} type="number" step="0.01" value={p.enBanco ?? (euros[i] === null ? "" : String(euros[i]))} onChange={(e) => poner(clave, { enBanco: e.target.value })} />}</td>}
                    <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar ${cual}`} onClick={() => setPartidas((lista) => lista.filter((x) => x !== p))}>✕</button></td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      <p className="botones-lineas"><button type="button" className="btn small secondary" onClick={() => setAnadiendo(true)}>+ Añadir vencimientos</button></p>
      {resumen}
      <div className="rejilla"><Campo etiqueta="Notas" id="op_notas" ancho={6}><textarea id="op_notas" rows={2} maxLength={1000} value={notas} onChange={(e) => setNotas(e.target.value)} /></Campo></div>
    </>
  );

  return (
    <>
      <Ficha titulo={compra ? "Nuevo pago" : "Nuevo cobro"} textoGuardar={`Registrar ${nombre.toLowerCase()}`} onGuardar={registrar} onCerrar={onCerrar}
        subtitulo={terceros.length === 1 ? <strong>{terceros[0][1]}</strong> : terceros.length > 1 ? `${terceros.length} ${compra ? "proveedores" : "clientes"}` : undefined}
        pestanas={[
          { id: "vencimientos", titulo: "Vencimientos", contenido: vencimientos },
          { id: "gastos", titulo: conceptos.length > 0 ? `Gastos y ajustes (${conceptos.length})` : "Gastos y ajustes", contenido: <><ConceptosOperacion conceptos={conceptos} ofrecidos={ofrecidos} onCambio={setConceptos} />{resumen}</> },
        ]}
      />
      {anadiendo && (
        <SelectorVencimientos sentido={sentido} tercero={terceros.length === 1 ? { id: terceros[0][0], nombre: terceros[0][1] } : null} incluidos={incluidos} onCerrar={() => setAnadiendo(false)}
          onElegir={(nuevas) => { setPartidas((l) => [...l, ...nuevas.map(partidaDe)]); setAnadiendo(false); }} />
      )}
    </>
  );
}
