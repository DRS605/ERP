import { useEffect, useMemo, useState } from "react";
import { CambioDeImportes } from "../components/CambioDeImportes";
import { ElegirFacturas } from "../components/ElegirFacturas";
import { Enlace } from "../components/Enlace";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasPorRectificar } from "../components/LineasPorRectificar";
import { TotalesFactura } from "../components/TotalesFactura";
import { api } from "../lib/cliente";
import { CAUSAS_RECTIFICACION, tiposRectificativa, type CausaRectificacion, type Factura, type MetodoRectificacion, type TipoRectificativa } from "../lib/facturas";
import { cantidad, fecha, trimestre } from "../lib/format";
import { useImpuestos } from "../lib/impuestos";
import { ContextoMoneda, dineroEn, useDinero, type MonedaEnUso } from "../lib/moneda";
import {
  cuerpoParaPrever, cuerpoRectificar, faltaEnRectificativa, formularioRectificar, metodoRectificar, noSePuedenCorregirSusDatos, rutaPropuesta, SOLO_SUPLIDOS, useRectificativaPrevista,
  type ControlRectificativa, type FormularioRectificar, type RectificacionPropuesta,
} from "../lib/rectificar";
import { useSeriesDeFactura } from "../lib/series";

interface Props {
  /** La factura desde la que se entra y las demás que se corrigen con ella. */
  facturas: string[];
  onHecha: (rectificativa: Pick<Factura, "id" | "numeroCompleto">) => void;
  onCerrar: () => void;
}

/** Corrige una o varias facturas de un cliente: se escribe cómo han de quedar y se ve lo que sale antes de emitirla. */
export function RectificarFactura({ facturas, onHecha, onCerrar }: Props) {
  const [ids, setIds] = useState(facturas);
  const [propuesta, setPropuesta] = useState<RectificacionPropuesta | null>(null);
  const [error, setError] = useState("");
  const [form, setForm] = useState<FormularioRectificar>(formularioRectificar);
  const [eligiendo, setEligiendo] = useState(false);
  const { impuestos } = useImpuestos(true);
  const series = useSeriesDeFactura(form.fechaEmision, "Rectificativa");

  const cuales = ids.join();
  useEffect(() => {
    let vigente = true;
    const pedidas = cuales.split(",");
    api.get<RectificacionPropuesta>(rutaPropuesta(pedidas))
      .then((p) => { if (vigente) { setPropuesta(p); setError(""); } })
      .catch((e: Error) => {
        if (!vigente) return;
        setError(e.message);
        // La que no se puede corregir con las demás no se queda puesta.
        if (pedidas.length > 1) setIds((antes) => (antes.join() === cuales ? antes.slice(0, Math.max(1, facturas.length === 1 ? 1 : antes.length - 1)) : antes));
      });
    return () => { vigente = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cuales]);

  const moneda = useMemo<MonedaEnUso>(() => ({ divisa: propuesta?.divisa ?? "EUR", aplicado: propuesta?.cambio ?? 1 }), [propuesta]);
  const poner = (cambio: Partial<FormularioRectificar>) => setForm((f) => ({ ...f, ...cambio }));
  const porcentajeDe = (codigo: string) => impuestos.find((i) => i.codigo === codigo)?.porcentaje ?? 0;
  const cuerpo = propuesta && cuerpoRectificar(form, propuesta, porcentajeDe);
  const previa = useRectificativaPrevista(propuesta && cuerpo && cuerpoParaPrever(form, propuesta, cuerpo));

  if (!propuesta || !cuerpo) {
    return (
      <Ficha titulo="Rectificar" soloLectura onCerrar={onCerrar} onGuardar={() => undefined}
        pestanas={[{ id: "corrige", titulo: "Qué se corrige", contenido: error ? <p className="aviso error" role="alert">{error}</p> : <p className="muted">Cargando…</p> }]} />
    );
  }

  const varias = propuesta.facturas.length > 1;
  const { dinero } = dineroEn(propuesta.divisa);
  const titulo = varias ? `Rectificar ${propuesta.facturas.length} facturas` : `Rectificar ${propuesta.facturas[0].numero}`;
  async function emitir() {
    const falta = faltaEnRectificativa(form, propuesta!, cuerpo!);
    if (falta) throw new ErrorFicha(falta, "corrige");
    onHecha(await api.post<Factura>("/facturas/rectificar", cuerpo));
  }
  const { prevista } = previa;

  return (
    <ContextoMoneda.Provider value={moneda}>
      <Ficha titulo={titulo} soloLectura onCerrar={onCerrar} onGuardar={() => undefined} principal={{ texto: "Emitir rectificativa", onHacer: emitir }}
        subtitulo={<><span>{propuesta.clienteNombre}</span>{prevista && <span className={previa.alDia ? undefined : "calculando"}>· {dinero(prevista.importes.total)}</span>}</>}
        pestanas={[
          {
            id: "corrige", titulo: "Qué se corrige",
            contenido: (
              <>
                {error && <p className="aviso error" role="alert">{error}</p>}
                <ComoSeCorrige form={form} poner={poner} propuesta={propuesta} metodo={cuerpo.metodo} series={series} />
                <LineasPorRectificar propuesta={propuesta} metodo={cuerpo.metodo} form={form} onCambio={setForm} impuestos={impuestos} onDejarFuera={(id) => setIds((antes) => antes.filter((x) => x !== id))}
                  onOtras={cuerpo.metodo === "Diferencias" && propuesta.clienteId && !propuesta.deTicket ? () => setEligiendo(true) : undefined} />
                <ComoQueda previa={previa} form={form} poner={poner} soloSuplidos={cuerpo.metodo === "Diferencias" && cuerpo.lineas.length === 0 && cuerpo.suplidos.length > 0} />
              </>
            ),
          },
          { id: "sale", titulo: "Así sale", contenido: <AsiSale previa={previa} entera={cuerpo.metodo === "Sustitucion"} conCausa={!!form.causa} /> },
        ]} />
      {eligiendo && <ElegirFacturas clienteId={propuesta.clienteId!} divisa={propuesta.divisa} puestas={ids} onCerrar={() => setEligiendo(false)} onElegir={(mas) => { setEligiendo(false); setIds((antes) => [...antes, ...mas]); }} />}
    </ContextoMoneda.Provider>
  );
}

const METODOS: { valor: MetodoRectificacion; nombre: string; detalle: string }[] = [
  { valor: "Diferencias", nombre: "Solo lo que cambia", detalle: "La factura sigue valiendo. Si se le quita algo, se descuenta de lo que falte por cobrar y lo demás queda a favor del cliente." },
  { valor: "Sustitucion", nombre: "La factura entera otra vez", detalle: "Ocupa el lugar de la original, con sus vencimientos y sus cobros." },
];

/** Por qué, de qué manera, con qué clave y qué día. */
function ComoSeCorrige({ form, poner, propuesta, metodo, series }: {
  form: FormularioRectificar; poner: (cambio: Partial<FormularioRectificar>) => void; propuesta: RectificacionPropuesta; metodo: MetodoRectificacion; series: string[];
}) {
  const tipos = tiposRectificativa(propuesta.deTicket);
  const suClave = tipos.length === 1 ? tipos[0].valor : CAUSAS_RECTIFICACION.find((c) => c.valor === form.causa)?.tipo ?? "";
  const imposible = (m: MetodoRectificacion) => metodoRectificar({ causa: form.causa, metodo: m }, propuesta) !== m;
  return (
    <>
      <div className="rejilla">
        <Campo etiqueta="Por qué se corrige" id="rf_causa" ancho={3}>
          <select id="rf_causa" autoFocus value={form.causa} onChange={(e) => poner({ causa: e.target.value as CausaRectificacion | "", tipo: "" })}>
            <option value=""></option>
            {CAUSAS_RECTIFICACION.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Clave para Hacienda" id="rf_tipo" ancho={3}>
          <select id="rf_tipo" disabled={!form.causa || tipos.length === 1} value={form.tipo || suClave} onChange={(e) => poner({ tipo: e.target.value as TipoRectificativa })}>
            {!suClave && <option value=""></option>}
            {tipos.map((t) => <option key={t.valor} value={t.valor}>{t.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta={form.causa === "Otra" ? "Explicación" : "Explicación, si hace falta"} id="rf_motivo" ancho={6}><input id="rf_motivo" maxLength={300} value={form.motivo} onChange={(e) => poner({ motivo: e.target.value })} /></Campo>
        <Campo etiqueta="Fecha de la rectificativa" id="rf_fecha"><input id="rf_fecha" type="date" min={propuesta.facturas[propuesta.facturas.length - 1].fechaEmision} value={form.fechaEmision} onChange={(e) => poner({ fechaEmision: e.target.value })} /></Campo>
        {series.some((s) => s !== propuesta.serie) && (
          <Campo etiqueta="Serie" id="rf_serie">
            <select id="rf_serie" value={form.serie} onChange={(e) => poner({ serie: e.target.value })}>
              <option value="">La del cliente · {propuesta.serie}</option>
              {series.filter((s) => s !== propuesta.serie).map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
          </Campo>
        )}
        {metodo === "Sustitucion" && <Campo etiqueta="Retención de IRPF, %" id="rf_irpf"><input id="rf_irpf" type="number" step="any" min={0} max={100} className="num" value={form.irpf || String(propuesta.porcentajeIrpf)} onChange={(e) => poner({ irpf: e.target.value })} /></Campo>}
      </div>
      <div className="elegir-destino metodo-rectificar" role="radiogroup" aria-label="Qué lleva la rectificativa">
        {METODOS.map((m) => (
          <label key={m.valor} className="casilla">
            <input type="radio" name="rf_metodo" checked={metodo === m.valor} disabled={imposible(m.valor)} onChange={() => poner({ metodo: m.valor })} />
            <span>{m.nombre}<span className="dato-menor">{m.detalle}</span></span>
          </label>
        ))}
      </div>
      {propuesta.noSePuedeRehacer && <p className="aviso" role="note">{propuesta.noSePuedeRehacer}</p>}
      {noSePuedenCorregirSusDatos(form, propuesta) ? (
        <p className="aviso error" role="alert">Los datos del cliente van en toda la factura. {propuesta.facturas.length > 1 ? "Corrige cada una por su lado, entera." : "Quítalo todo con la causa «La venta queda sin efecto» y haz otra factura con los datos buenos."}</p>
      ) : form.causa === "ErrorDatosCliente" && (
        <p className="aviso" role="note"><span>Sale con los datos que tiene hoy {propuesta.clienteId ? <>la <Enlace a={`/clientes/${propuesta.clienteId}`}>ficha del cliente</Enlace></> : "la ficha del cliente"}: corrígelos allí antes de emitirla.</span></p>
      )}
    </>
  );
}

/** Lo que suman las facturas antes y después, y si lo que se quita vuelve al almacén. */
function ComoQueda({ previa: { prevista: p, error, alDia }, form, poner, soloSuplidos }: { previa: ControlRectificativa; form: FormularioRectificar; poner: (cambio: Partial<FormularioRectificar>) => void; soloSuplidos: boolean }) {
  return (
    <section aria-label="Cómo queda">
      <h3 className="seccion-ficha">Cómo queda</h3>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {soloSuplidos ? <p className="aviso" role="note">{SOLO_SUPLIDOS}</p> : p ? (
        <>
          <CambioDeImportes antes={p.antes} despues={p.despues} diferencia={p.diferencia} calculando={!alDia} />
          {p.quitaMercancia && <label className="casilla"><input type="checkbox" checked={form.vuelveMercancia} onChange={(e) => poner({ vuelveMercancia: e.target.checked })} />La mercancía que se quita vuelve al almacén</label>}
          {p.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
        </>
      ) : !error && <p className="nota-corregida" role="status">Todavía no cambia nada: escribe en las líneas cómo ha de quedar.</p>}
    </section>
  );
}

/** El documento que se va a emitir, con sus líneas, sus importes y la declaración en la que va. */
function AsiSale({ previa: { prevista: p, error, alDia }, entera, conCausa }: { previa: ControlRectificativa; entera: boolean; conCausa: boolean }) {
  const { dinero, unitario } = useDinero();
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!p) return <p className="vacio-ficha">Se verá aquí en cuanto cambies algo en las líneas.</p>;
  const conDto = p.lineas.some((l) => l.porcentajeDescuento);
  const conFactura = p.lineas.some((l) => l.facturaNumero);
  return (
    <>
      <p className="nota-corregida">Serie {p.serie}, del {fecha(p.fechaEmision)}. La operación es la de la factura que corrige, del {fecha(p.fechaOperacion)}{conCausa && <>, y lo que cambia va en la declaración del {trimestre(p.fechaDevengo)}</>}.</p>
      <div className="tabla-desplazable">
        <table className={`tabla-ficha tabla-lineas${alDia ? "" : " calculando"}`} aria-label="Líneas de la rectificativa">
          <thead><tr>{conFactura && <th>Corrige</th>}<th>Descripción</th><th className="num">Cantidad</th><th className="num">Precio</th>{conDto && <th className="num">Dto. %</th>}<th className="num">Impuesto</th><th className="num">Base</th></tr></thead>
          <tbody>
            {p.lineas.map((l, i) => (
              <tr key={i}>
                {conFactura && <td data-titulo="Corrige">{l.facturaNumero ? <span className="mono">{l.facturaNumero}</span> : "Todas"}</td>}
                <td data-titulo="Descripción">{l.descripcion}</td>
                <td data-titulo="Cantidad" className="num">{cantidad(l.cantidad)}</td>
                <td data-titulo="Precio" className="num">{unitario(l.precioEnUnidadPrecio ?? l.precioUnitario, 6)}{l.precioEnUnidadPrecio !== null && `/${l.unidadPrecio}`}</td>
                {conDto && <td data-titulo="Dto. %" className="num">{l.porcentajeDescuento ? cantidad(l.porcentajeDescuento) : ""}</td>}
                <td data-titulo="Impuesto" className="num">{cantidad(l.porcentajeIva)} %</td>
                <td data-titulo="Base" className="num">{dinero(l.base)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <TotalesFactura base={p.importes.base} impuestos={p.impuestos} cuota={p.importes.iva} recargo={p.importes.recargo} porcentajeIrpf={0} retencion={p.importes.retencion} suplidos={p.suplidos} total={p.importes.total} calculando={!alDia} />
      {entera && <p className="nota-totales" role="note">En la rectificativa se dice también lo que cambia: {dinero(p.diferencia.total)}, con una base de {dinero(p.diferencia.base)}.</p>}
    </>
  );
}
