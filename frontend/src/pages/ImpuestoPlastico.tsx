import { useCallback, useEffect, useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import {
  ACTIVIDADES, actividadDe, apunteDeCuadre, CONCEPTOS, DECISIONES, DESTINOS, ejerciciosHasta, esActividad, filasCasillas, kilos, libroImpreso, motivoDe, nombrePeriodo, nombreRegimen, periodosDe,
  type ActividadPlastico, type AsientoPlastico, type ConceptoPlastico, type CuadrePlastico, type DestinoPlastico, type LiquidacionPlastico, type OperacionPlastico, type PeriodoPlastico, type RectificacionPlastico,
} from "../lib/modelo592";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { ApuntePlastico, type ApunteAbierto } from "../components/ApuntePlastico";
import { Confirmacion } from "../components/BajaTercero";
import { DatosPlastico } from "../components/DatosPlastico";
import { AsientoPrevisto, faltaPorContabilizar, PresentadasPlastico, PresentarPlastico } from "../components/DeclaracionesPlastico";

const RUTA = "/impuesto-plastico";

/**
 * Impuesto sobre los envases de plástico (A7f2): el modelo 592 de quien fabrica y de quien compra en la UE, y el A22 de quien pide la
 * devolución. Cada periodo, con sus casillas, su libro, lo que hay que decidir antes de presentarlo y su asiento.
 */
export function ImpuestoPlastico() {
  const toast = useToast();
  const [parametros, setParametros] = useSearchParams();
  const pedida = parametros.get("actividad");
  const actividad: ActividadPlastico = esActividad(pedida) ? pedida : "Adquirente";
  const [ejercicio, periodo] = [parametros.get("ejercicio") ?? "", parametros.get("periodo") ?? ""];
  const [destino, setDestino] = useState<DestinoPlastico | null>(null);
  const [p, setP] = useState<PeriodoPlastico | null>(null);
  const [presentadas, setPresentadas] = useState<LiquidacionPlastico[]>([]);
  const [error, setError] = useState("");
  const [vuelta, setVuelta] = useState(0);
  const [dialogo, setDialogo] = useState<"datos" | "presentar" | null>(null);
  const [apunte, setApunte] = useState<ApunteAbierto | null>(null);
  const [quitando, setQuitando] = useState<AsientoPlastico | null>(null);
  const [ocupado, setOcupado] = useState<"pdf" | "csv" | null>(null);
  const puede = sesion.tienePermiso("contabilidad.gestionar");

  const consulta = `?actividad=${actividad}${periodo ? `&ejercicio=${ejercicio}&periodo=${periodo}` : ""}`;
  useEffect(() => {
    let vivo = true;
    setError("");
    api.get<PeriodoPlastico>(`${RUTA}${consulta}${destino ? `&destino=${destino}` : ""}`)
      .then((r) => vivo && setP(r))
      .catch((e: Error) => {
        if (!vivo) return;
        setP(null);
        setError(e.message || "No se pudo calcular el periodo.");
      });
    return () => {
      vivo = false;
    };
  }, [consulta, destino, vuelta]);
  useEffect(() => {
    let vivo = true;
    api.get<LiquidacionPlastico[]>(`${RUTA}/presentadas?actividad=${actividad}`).then((l) => vivo && setPresentadas(Array.isArray(l) ? l : [])).catch(() => vivo && setPresentadas([]));
    return () => {
      vivo = false;
    };
  }, [actividad, vuelta]);

  const ir = useCallback((a: ActividadPlastico, e?: number | string, per?: string) => {
    setDestino(null);
    setParametros(per ? { actividad: a, ejercicio: String(e), periodo: per } : { actividad: a });
  }, [setParametros]);
  const refrescar = (mensaje: string) => {
    toast(mensaje, "ok");
    setVuelta((v) => v + 1);
  };

  async function descargar(formato: "pdf" | "csv") {
    if (!p) return;
    setOcupado(formato);
    const nombre = `${{ Fabricante: "contabilidad-plastico", Adquirente: "libro-existencias-plastico", Devolucion: "devolucion-plastico" }[p.actividad]}-${p.ejercicio}-${p.periodo}`;
    await (formato === "csv" ? descargarListado(`${RUTA}/libro?actividad=${p.actividad}&ejercicio=${p.ejercicio}&periodo=${p.periodo}`, `${nombre}.csv`) : descargarListado("/informes/pdf", `${nombre}.pdf`, libroImpreso(p)))
      .catch((e: Error) => toast(e.message || "No se pudo descargar.", "err"));
    setOcupado(null);
  }

  const abrirApunte = (datos: ApunteAbierto["datos"], id?: string) => setApunte({ actividad: p!.actividad, id, datos });
  const corregir = (a: AsientoPlastico) => abrirApunte({ ...a }, a.apunteId!);
  const decidir = (r: RectificacionPlastico, concepto: ConceptoPlastico) => abrirApunte({ ...r, concepto, regimen: "Sujeto", justificante: r.documento });
  const pedir = (o: OperacionPlastico) => abrirApunte({ ...o, concepto: "Solicitud", regimen: "Sujeto", motivo: "d", justificante: "" });

  const a = actividadDe(actividad);
  const elegido = destino ?? p?.destinos[0] ?? "SinCuota";
  const editable = puede && !!p && !p.presentada;
  return (
    <div className="impuesto-plastico">
      <div className="cabecera-lista">
        <h1>Impuesto de los envases de plástico</h1>
        <div className="acciones-lista">
          <button type="button" className="btn secondary" onClick={() => setDialogo("datos")}>Datos del impuesto</button>
          {editable && <button type="button" className="btn secondary" onClick={() => setApunte({ actividad })}>Nuevo apunte</button>}
          {editable && <button type="button" className="btn" disabled={!!p.impedimento} onClick={() => setDialogo("presentar")}>Registrar presentación</button>}
        </div>
      </div>

      <div className="acciones-lista filtros-lista barra-periodo">
        <div className="segmentado" role="group" aria-label="Declaración">
          {ACTIVIDADES.map((x) => <button key={x.valor} type="button" className={x.valor === actividad ? "activo" : ""} aria-pressed={x.valor === actividad} onClick={() => ir(x.valor)}>{x.nombre}</button>)}
        </div>
        {p && (
          <>
            <select aria-label="Periodo" value={p.periodo} onChange={(e) => ir(actividad, p.ejercicio, e.target.value)}>
              {periodosDe(p.mensual).map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}
            </select>
            <select aria-label="Año" value={p.ejercicio} onChange={(e) => ir(actividad, e.target.value, p.periodo)}>
              {ejerciciosHasta(Math.max(Number(hoyIso().slice(0, 4)), p.ejercicio)).map((x) => <option key={x} value={x}>{x}</option>)}
            </select>
          </>
        )}
      </div>

      {error && <p className="aviso error" role="alert">{error}</p>}
      {!p && !error && <p className="vacio-ficha">Calculando…</p>}
      {p && (
        <>
          <Resumen p={p} destino={elegido} onDestino={setDestino} puede={puede} />
          <PorRevisar p={p} puede={editable} onDecidir={decidir} />
          <Propuestas p={p} puede={editable} onPedir={pedir} />
          <Cuadre p={p} puede={editable} onApuntar={(c) => abrirApunte(apunteDeCuadre(c, p, hoyIso()))} />
          <section className="tarjeta-lista tarjeta-seccion" aria-label={a.libro}>
            <div className="cabecera-tarjeta en-linea">
              <h2>{a.libro}</h2>
              <span className="acciones-cabecera">
                {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small secondary" disabled={!p.libro.length || ocupado !== null} onClick={() => void descargar("pdf")}>{ocupado === "pdf" ? "Generando…" : "Imprimir"}</button>}
                <button type="button" className="btn small secondary" disabled={!p.libro.length || ocupado !== null} onClick={() => void descargar("csv")}>{ocupado === "csv" ? "Descargando…" : "Descargar CSV"}</button>
              </span>
            </div>
            {p.libro.length === 0 ? <p className="vacio-ficha">{p.actividad === "Devolucion" ? "Sin devoluciones solicitadas en el periodo." : "Sin movimientos en este periodo."}</p>
              : <Libro asientos={p.libro} actividad={p.actividad} etiqueta={a.libro} onCorregir={editable ? corregir : undefined} onQuitar={editable ? setQuitando : undefined} />}
          </section>
          {p.sinEfecto.length > 0 && (
            <section className="tarjeta-lista tarjeta-seccion" aria-label="Devuelto al almacén">
              <div className="cabecera-tarjeta"><h2>Devuelto al almacén</h2></div>
              <Libro asientos={p.sinEfecto} actividad={p.actividad} etiqueta="Devuelto al almacén" onCorregir={editable ? corregir : undefined} onQuitar={editable ? setQuitando : undefined} />
            </section>
          )}
        </>
      )}
      <PresentadasPlastico lista={presentadas} abierta={p?.presentada?.id ?? ""} onAbrir={(l) => ir(l.actividad, l.ejercicio, l.periodo)} onCambio={refrescar} />

      {dialogo === "datos" && <DatosPlastico puede={puede} onCerrar={() => setDialogo(null)} onGuardado={() => { setDialogo(null); refrescar("Datos del impuesto guardados."); }} />}
      {dialogo === "presentar" && p && (
        <PresentarPlastico p={p} destino={elegido} onCerrar={() => setDialogo(null)}
          onHecho={(l) => { setDialogo(null); refrescar(l.asientoNumero ? `Declaración registrada, con el asiento ${l.asientoNumero}.` : "Declaración registrada."); }} />
      )}
      {apunte && <ApuntePlastico apunte={apunte} onCerrar={() => setApunte(null)} onGuardado={(m) => { setApunte(null); refrescar(m); }} />}
      {quitando && (
        <Confirmacion titulo="Quitar el apunte" textoAceptar="Quitar" peligro onCancelar={() => setQuitando(null)}
          onAceptar={async () => { await api.del(`${RUTA}/apuntes/${quitando.apunteId}`); setQuitando(null); refrescar("Apunte eliminado."); }}>
          {CONCEPTOS[quitando.concepto]} de {quitando.articulo}, {kilos(Math.abs(quitando.kg))}.
        </Confirmacion>
      )}
    </div>
  );
}

function Resumen({ p, destino, onDestino, puede }: { p: PeriodoPlastico; destino: DestinoPlastico; onDestino: (d: DestinoPlastico) => void; puede: boolean }) {
  const a = actividadDe(p.actividad);
  const plazos = [
    `Del ${fecha(p.desde)} al ${fecha(p.hasta)}`, `presentación hasta el ${fecha(p.finPlazo)}`, p.finDomiciliacion && `domiciliado, hasta el ${fecha(p.finDomiciliacion)}`,
    p.finPlazoLibro && `el libro, hasta el ${fecha(p.finPlazoLibro)}`,
  ].filter(Boolean).join(" · ");
  return (
    <section className="tarjeta-lista tarjeta-seccion" aria-label="Declaración del periodo">
      <div className="cabecera-tarjeta en-linea">
        <h2>{a.modelo} · {nombrePeriodo(p.periodo, p.ejercicio)}</h2>
        <span className={p.presentada ? "pill ok" : "pill"}>{p.presentada ? `Presentada el ${fecha(p.presentada.fecha)}` : "Sin presentar"}</span>
      </div>
      <div className="cuerpo-tarjeta">
        <p className="nota-campo" role="note">{plazos}{p.cip && <> · CIP <span className="mono">{p.cip}</span></>}</p>
        {p.impedimento && <p className="aviso" role="status">{p.impedimento}</p>}
        {p.cambios && <p className="aviso" role="status">{p.cambios}</p>}
        {p.avisos.map((x) => <p key={x} className="aviso">{x}</p>)}
        {faltaPorContabilizar(p) && (
          <p className="aviso">
            Las facturas contabilizadas del periodo dejan {eur(p.asiento!.enFacturas)} en la cuenta del impuesto y la declaración da {eur(p.casillas.cuota - p.casillas.deduccion)}. <Link to="/contabilidad">Comprobar facturas sin contabilizar</Link>.
          </p>
        )}
        <div className="dos-columnas">
          <table className="tabla-ficha casillas-modelo" aria-label="Casillas">
            <tbody>
              {filasCasillas(p).map((f) => (
                <tr key={f.nombre} className={f.fuerte ? "fuerte" : undefined}>
                  {p.actividad !== "Devolucion" && <td className="mono casilla-numero">{f.casilla}</td>}
                  <th scope="row">{f.nombre}</th>
                  <td className="num">{f.valor}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <div>
            {!p.presentada && p.destinos.length > 1 && (
              <div className="segmentado separado" role="group" aria-label="Destino del saldo">
                {p.destinos.map((d) => <button key={d} type="button" className={d === destino ? "activo" : ""} aria-pressed={d === destino} disabled={!puede} onClick={() => onDestino(d)}>{DESTINOS[d]}</button>)}
              </div>
            )}
            {!p.presentada && p.aFavor > 0 && <p className="nota-campo" role="note">Saldo a favor de declaraciones anteriores: {eur(p.aFavor)}.</p>}
            {p.compensaciones.map((c) => <p key={c.liquidacionId} className="nota-campo" role="note">Compensación del {c.periodo}: {eur(c.importe)}.</p>)}
            {p.asiento?.impedimento && <p className="nota-campo" role="note">{p.asiento.impedimento}</p>}
            {p.asiento && !p.asiento.impedimento && p.asiento.lineas.length > 0 && !faltaPorContabilizar(p) && <><h3 className="seccion-ficha">Asiento al presentarla</h3><AsientoPrevisto lineas={p.asiento.lineas} /></>}
            {p.actividad === "Fabricante" && p.asiento && !p.asiento.impedimento && p.asiento.lineas.length === 0 && p.casillas.cuota > 0 && <p className="nota-campo" role="note">Cuota contabilizada con las facturas: la presentación no genera asiento.</p>}
          </div>
        </div>
      </div>
    </section>
  );
}

function PorRevisar({ p, puede, onDecidir }: { p: PeriodoPlastico; puede: boolean; onDecidir: (r: RectificacionPlastico, concepto: ConceptoPlastico) => void }) {
  if (p.porRevisar.length === 0) return null;
  return (
    <section className="tarjeta-lista tarjeta-seccion" aria-label="Pendiente de revisar">
      <div className="cabecera-tarjeta">
        <h2>Pendiente de revisar</h2>
        <p className="nota-campo" role="note">Rectificativas con envases ya declarados. No afectan a la cuota hasta indicar el destino.</p>
      </div>
      <Tabla etiqueta="Rectificativas por revisar" columnas={["Rectificativa", "Fecha", "Cliente", "Producto", "Kg|num", "No reciclados|num", ""]}>
        {p.porRevisar.map((r) => (
          <tr key={`${r.documentoId}|${r.productoId}`}>
            <td data-titulo="Rectificativa" className="mono"><span>{r.documento}<span className="dato-menor">Corrige {r.corrige}</span></span></td>
            <td data-titulo="Fecha">{fecha(r.fecha)}</td>
            <td data-titulo="Cliente">{r.tercero}</td>
            <td data-titulo="Producto"><Producto id={r.productoId} nombre={r.articulo} /></td>
            <td data-titulo="Kg" className="num">{num(r.kg)}</td>
            <td data-titulo="No reciclados" className="num">{num(r.kgNoReciclado)}</td>
            <td className="acciones-fila">
              {puede && (
                <select className="elegir-decision" aria-label={`Resultado de ${r.documento}`} value="" onChange={(e) => onDecidir(r, e.target.value as ConceptoPlastico)}>
                  <option value="" disabled>Descripción</option>
                  {DECISIONES.map((d) => <option key={d.concepto} value={d.concepto}>{d.nombre}</option>)}
                </select>
              )}
            </td>
          </tr>
        ))}
      </Tabla>
    </section>
  );
}

function Propuestas({ p, puede, onPedir }: { p: PeriodoPlastico; puede: boolean; onPedir: (o: OperacionPlastico) => void }) {
  if (p.propuestas.length === 0) return null;
  return (
    <section className="tarjeta-lista tarjeta-seccion" aria-label="Devolución que se puede solicitar">
      <div className="cabecera-tarjeta">
        <h2>Devolución que se puede solicitar</h2>
        <p className="nota-campo" role="note">Ventas fuera de España de envases adquiridos en España. Se requiere la factura o el certificado del proveedor con el impuesto pagado.</p>
      </div>
      <Tabla etiqueta="Ventas con derecho a devolución" columnas={["Documento", "Fecha", "Cliente", "Producto", "No reciclados|num", "A devolver|num", ""]}>
        {p.propuestas.map((o) => (
          <tr key={`${o.documentoId}|${o.productoId}`}>
            <td data-titulo="Documento" className="mono">{o.documento}</td>
            <td data-titulo="Fecha">{fecha(o.fecha)}</td>
            <td data-titulo="Cliente"><span>{o.tercero}{o.nif && <span className="dato-menor">{o.nif}</span>}</span></td>
            <td data-titulo="Producto"><Producto id={o.productoId} nombre={o.articulo} /></td>
            <td data-titulo="No reciclados" className="num">{num(o.kgNoReciclado)}</td>
            <td data-titulo="A devolver" className="num">{eur(o.kgNoReciclado * p.casillas.tipo)}</td>
            <td className="acciones-fila">{puede && <button type="button" className="btn small" onClick={() => onPedir(o)}>Pedir</button>}</td>
          </tr>
        ))}
      </Tabla>
    </section>
  );
}

function Cuadre({ p, puede, onApuntar }: { p: PeriodoPlastico; puede: boolean; onApuntar: (c: CuadrePlastico) => void }) {
  if (p.cuadre.length === 0) return null;
  // Lo devuelto ya está en el almacén y todavía no en el libro: apuntar ahora la diferencia lo contaría dos veces.
  const pendientes = new Set(p.porRevisar.map((r) => r.productoId));
  return (
    <section className="tarjeta-lista tarjeta-seccion" aria-label="Libro y almacén">
      <div className="cabecera-tarjeta"><h2>Libro y almacén</h2></div>
      <Tabla etiqueta="Libro y almacén, en kilos" columnas={["Producto", "Inicial|num", "Fabricado|num", "Entregado|num", "Bajas|num", "Final|num", "En el almacén|num", "Diferencia|num", ""]}>
        {p.cuadre.map((c) => (
          <tr key={c.productoId}>
            <td data-titulo="Producto"><Producto id={c.productoId} nombre={c.articulo} /></td>
            <td data-titulo="Inicial" className="num">{num(c.inicial)}</td>
            <td data-titulo="Fabricado" className="num">{num(c.fabricado)}</td>
            <td data-titulo="Entregado" className="num">{num(c.entregado)}</td>
            <td data-titulo="Bajas" className="num">{num(c.bajas)}</td>
            <td data-titulo="Existencias" className="num">{num(c.queda)}</td>
            <td data-titulo="En el almacén" className="num">{num(c.almacen)}</td>
            <td data-titulo="Diferencia" className={c.diferencia ? "num neg" : "num"}>{c.diferencia ? <strong>{num(c.diferencia)}</strong> : num(0)}</td>
            <td className="acciones-fila">
              {puede && c.diferencia !== 0 && (pendientes.has(c.productoId)
                ? <span className="dato-menor">Avisos previos</span>
                : <button type="button" className="btn small secondary" onClick={() => onApuntar(c)}>Registrar diferencia</button>)}
            </td>
          </tr>
        ))}
      </Tabla>
    </section>
  );
}

function Libro({ asientos, actividad, etiqueta, onCorregir, onQuitar }: {
  asientos: AsientoPlastico[]; actividad: ActividadPlastico; etiqueta: string; onCorregir?: (a: AsientoPlastico) => void; onQuitar?: (a: AsientoPlastico) => void;
}) {
  const numerado = asientos.some((a) => a.numero > 0);
  return (
    <Tabla etiqueta={etiqueta} columnas={[...(numerado ? ["N.º|num"] : []), "Fecha", actividad === "Devolucion" ? "Motivo" : "Concepto", "Producto", "Justificante", "Kg|num", "No reciclados|num", "Tributación", "Tercero", ""]}>
      {asientos.map((a, i) => (
        <tr key={i}>
          {numerado && <td data-titulo="N.º" className="num">{a.numero}</td>}
          <td data-titulo="Fecha">{fecha(a.fecha)}</td>
          <td data-titulo={actividad === "Devolucion" ? "Motivo" : "Concepto"}>{actividad === "Devolucion" ? motivoDe(a.motivo) : CONCEPTOS[a.concepto]}</td>
          <td data-titulo="Producto"><Producto id={a.productoId} nombre={a.articulo} /></td>
          <td data-titulo="Justificante">{a.justificante}</td>
          <td data-titulo="Kg" className={a.kg < 0 ? "num neg" : "num"}>{num(a.kg)}</td>
          <td data-titulo="No reciclados" className={a.kg < 0 ? "num neg" : "num"}>{num(a.kgNoReciclado)}</td>
          <td data-titulo="Tributación">{a.deduce && actividad !== "Devolucion" ? "Deduce" : a.concepto === "VueltaAlAlmacen" ? "No cambia" : nombreRegimen(a.regimen)}</td>
          <td data-titulo="Tercero"><span>{a.tercero ?? "—"}{a.nif && <span className="dato-menor">{a.nif}</span>}</span></td>
          <td className="acciones-fila">
            {a.apunteId && onCorregir && onQuitar && (
              <>
                <button type="button" className="btn small secondary" onClick={() => onCorregir(a)}>Corregir</button>
                <button type="button" className="btn small secondary" onClick={() => onQuitar(a)}>Quitar</button>
              </>
            )}
          </td>
        </tr>
      ))}
    </Tabla>
  );
}

function Tabla({ etiqueta, columnas, children }: { etiqueta: string; columnas: string[]; children: ReactNode }) {
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha" aria-label={etiqueta}>
        <thead>
          <tr>{columnas.map((c) => { const [titulo, clase] = c.split("|"); return titulo ? <th key={c} className={clase}>{titulo}</th> : <th key="acciones" aria-label="Acciones" />; })}</tr>
        </thead>
        <tbody>{children}</tbody>
      </table>
    </div>
  );
}

const Producto = ({ id, nombre }: { id: string | null; nombre: string }) => (id && sesion.tienePermiso("producto.leer") ? <Link className="enlace" to={`/productos/${id}?pestana=logistica`}>{nombre}</Link> : <>{nombre}</>);
const num = (n: number) => n.toLocaleString("es-ES", { minimumFractionDigits: 3, maximumFractionDigits: 3 }).replace("-", "−");
