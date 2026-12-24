import { useCallback, useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { DataTable, type Columna } from "../components/DataTable";
import { DetalleIvaImpagado } from "../components/DetalleIvaImpagado";
import { Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { Campo } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Modal } from "../components/Modal";
import { ReclamarCobro } from "../components/ReclamarCobro";
import { RecuperarIva } from "../components/RecuperarIva";
import { VolverARepercutir } from "../components/VolverARepercutir";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { ESTADOS_IVA, faltaPorHacer, nombreMedio, plazoIva, tieneRemedio, type IvaImpagado, type IvaImpagados as Datos, type RecuperacionIva } from "../lib/ivaImpagados";
import { dineroEn } from "../lib/moneda";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

/** Las facturas que no se cobran: de cuáles se puede recuperar el IVA que ya se ingresó, hasta cuándo y qué falta, y lo que ya se ha recuperado. */
export function IvaImpagados() {
  const [parametros, setParametros] = useSearchParams();
  const hechas = parametros.get("ver") === "recuperado";
  const [datos, setDatos] = useState<Datos | null>(null);
  const [recuperaciones, setRecuperaciones] = useState<RecuperacionIva[] | null>(null);
  const [error, setError] = useState("");
  const cargar = useCallback(() => {
    Promise.all([api.get<Datos>("/iva-impagados"), api.get<RecuperacionIva[]>("/iva-impagados/recuperaciones")])
      .then(([d, r]) => { setDatos(d); setRecuperaciones(Array.isArray(r) ? r : []); setError(""); })
      .catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const hoy = hoyIso();
  const porHacer = (recuperaciones ?? []).filter((r) => faltaPorHacer(r, hoy)).length;
  const seRecuperan = (datos?.facturas ?? []).filter((f) => f.situacion.estado === "SePuede").length;
  return (
    <div>
      <div className="cabecera-lista">
        <h1>IVA de impagados</h1>
        {datos && <div className="acciones-lista"><span className="pill" title={`El año pasado se vendieron ${eur(datos.ventasAnteriores)}. Con más de 6.010.121,04 € hay que esperar un año.`}>{datos.granEmpresa ? "Se puede al año" : "Se puede a los 6 meses"}</span></div>}
      </div>
      <div className="acciones-lista filtros-lista">
        <div className="segmentado" role="group" aria-label="Qué se ve">
          <button type="button" className={hechas ? "" : "activo"} aria-pressed={!hechas} onClick={() => setParametros({})}>Sin cobrar{seRecuperan > 0 && ` (${seRecuperan} por recuperar)`}</button>
          <button type="button" className={hechas ? "activo" : ""} aria-pressed={hechas} onClick={() => setParametros({ ver: "recuperado" })}>Recuperado{porHacer > 0 && ` (${porHacer} por hacer)`}</button>
        </div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {(!datos || !recuperaciones) && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && !hechas && <SinCobrar datos={datos} onCambio={cargar} onRecuperado={() => { cargar(); setParametros({ ver: "recuperado" }); }} />}
      {recuperaciones && hechas && <Recuperado lista={recuperaciones} onCambio={cargar} />}
    </div>
  );
}

function SinCobrar({ datos, onCambio, onRecuperado }: { datos: Datos; onCambio: () => void; onRecuperado: () => void }) {
  const [todas, setTodas] = useState(false);
  const [elegidas, setElegidas] = useState<Set<string>>(new Set());
  const [abierta, setAbierta] = useState<string | null>(null);
  const [dialogo, setDialogo] = useState<"reclamar" | "recuperar" | null>(null);
  const puede = sesion.tienePermiso("factura.emitir");
  const filas = useMemo(() => (todas ? datos.facturas : datos.facturas.filter((f) => tieneRemedio(f.situacion.estado))), [datos, todas]);
  const ocultas = datos.facturas.filter((f) => !tieneRemedio(f.situacion.estado)).length;
  const juntas = filas.filter((f) => elegidas.has(f.facturaId));
  const marcar = useCallback((claves: string[], si: boolean) => setElegidas((antes) => marcarFilas(antes, claves, si)), []);
  const detalle = datos.facturas.find((f) => f.facturaId === abierta);

  const columnas = useMemo<Columna<IvaImpagado>[]>(() => [
    ...(puede ? [{
      clave: "marca", titulo: "", cabecera: (v: IvaImpagado[]) => <MarcaFilas claves={v.map((f) => f.facturaId)} elegidos={elegidas} onMarcar={marcar} etiqueta="Elegir todas las facturas a la vista" />,
      render: (f: IvaImpagado) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[f.facturaId]} elegidos={elegidas} onMarcar={marcar} etiqueta={`Elegir ${f.numero}`} /></span>,
    }] : []),
    { clave: "numero", titulo: "Factura", valor: (f) => f.numero, render: (f) => <><strong className="mono entero">{f.numero}</strong><span className="dato-menor">{fecha(f.fecha)}</span></> },
    { clave: "fecha", titulo: "Emisión", soloExportar: true, valor: (f) => fecha(f.fecha), render: () => null },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (f) => f.clienteNombre, render: (f) => <>{f.clienteNombre}{f.enConcurso && <span className="dato-menor">En concurso</span>}</> },
    { clave: "vence", titulo: "Vencía", valor: (f) => f.vence, render: (f) => fecha(f.vence) },
    { clave: "pendiente", titulo: "Sin cobrar", numerica: true, valor: (f) => f.pendiente, render: (f) => dineroEn(f.divisa).dinero(f.pendiente) },
    { clave: "estado", titulo: "Situación", filtro: "opciones", valor: (f) => ESTADOS_IVA[f.situacion.estado].nombre, render: (f) => <><span className={`pill ${ESTADOS_IVA[f.situacion.estado].clase}`}>{ESTADOS_IVA[f.situacion.estado].nombre}</span>{f.situacion.motivo && <span className="dato-menor">{f.situacion.motivo}</span>}</> },
    { clave: "plazo", titulo: "Plazo", valor: (f) => (f.situacion.estado === "AunNo" ? f.situacion.desde : f.situacion.hasta) ?? "", exporta: (f) => plazoIva(f.situacion), render: (f) => plazoIva(f.situacion) },
    { clave: "reclamada", titulo: "Reclamada", valor: (f) => f.reclamaciones[f.reclamaciones.length - 1]?.fecha ?? "", render: (f) => { const r = f.reclamaciones[f.reclamaciones.length - 1]; return r ? <>{fecha(r.fecha)}<span className="dato-menor">{nombreMedio(r.medio)}</span></> : ""; } },
    { clave: "iva", titulo: "IVA", numerica: true, valor: (f) => f.situacion.cuota, render: (f) => (f.situacion.cuota > 0 ? <strong>{dineroEn(f.divisa).dinero(f.situacion.cuota)}</strong> : "") },
  ], [puede, elegidas, marcar]);

  const listas = juntas.length > 0 && juntas.every((f) => f.situacion.estado === "SePuede");
  const porMoneda = [...new Set(juntas.map((f) => f.divisa))].map((d) => dineroEn(d).dinero(juntas.filter((f) => f.divisa === d).reduce((t, f) => t + f.situacion.cuota, 0))).join(" y ");
  return (
    <>
      {puede && (
        <div className="acciones-lista filtros-lista">
          <button type="button" className="btn" disabled={!listas} title={juntas.length > 0 && !listas ? "Alguna de las elegidas aún no se puede recuperar" : undefined} onClick={() => setDialogo("recuperar")}>{listas ? `Recuperar ${porMoneda}` : "Recuperar el IVA"}</button>
          <button type="button" className="btn secondary" disabled={juntas.length === 0} onClick={() => setDialogo("reclamar")}>Anotar una reclamación</button>
        </div>
      )}
      <div className="tarjeta-lista">
        <DataTable nombres={["factura", "facturas"]} exportarComo="iva-impagados" columnas={columnas} filas={filas} claveFila={(f) => f.facturaId} onFila={(f) => setAbierta(f.facturaId)}
          vacio={ocultas > 0 ? "No hay facturas sin cobrar de las que se pueda recuperar el IVA." : "No hay facturas vencidas sin cobrar."} />
      </div>
      {ocultas > 0 && <label className="casilla"><input type="checkbox" checked={todas} onChange={(e) => setTodas(e.target.checked)} />Ver también {ocultas === 1 ? "otra de la que" : `otras ${ocultas} de las que`} no se recupera el IVA</label>}
      {dialogo === "reclamar" && <ReclamarCobro facturas={juntas} onCerrar={() => setDialogo(null)} onHecho={() => { setDialogo(null); onCambio(); }} />}
      {dialogo === "recuperar" && <RecuperarIva facturas={juntas} onCerrar={() => setDialogo(null)} onHecho={(r) => { setDialogo(null); setElegidas(new Set()); if (r.fallos.length > 0) onCambio(); else onRecuperado(); }} />}
      {detalle && (
        <Modal titulo={`${detalle.numero} · ${detalle.clienteNombre}`} onCerrar={() => setAbierta(null)} ancho={760}>
          <p>De {dineroEn(detalle.divisa).dinero(detalle.total)} faltan por cobrar <strong>{dineroEn(detalle.divisa).dinero(detalle.pendiente)}</strong>, vencidos el {fecha(detalle.vence)}. <Enlace a={`/facturas/${detalle.facturaId}`}>Ver la factura</Enlace></p>
          <DetalleIvaImpagado dato={detalle} onCambio={onCambio} />
        </Modal>
      )}
    </>
  );
}

function Recuperado({ lista, onCambio }: { lista: RecuperacionIva[]; onCambio: () => void }) {
  const hoy = hoyIso();
  const puede = sesion.tienePermiso("factura.emitir");
  const [dialogo, setDialogo] = useState<{ que: "comunicar" | "volver" | "enviar"; de: RecuperacionIva } | null>(null);
  const hecho = () => { setDialogo(null); onCambio(); };
  const columnas: Columna<RecuperacionIva>[] = [
    { clave: "numero", titulo: "Rectificativa", valor: (r) => r.numero, render: (r) => <><Enlace a={`/facturas/${r.id}`} className="mono">{r.numero}</Enlace><span className="dato-menor">{fecha(r.fecha)}</span></> },
    { clave: "fecha", titulo: "Fecha", soloExportar: true, valor: (r) => fecha(r.fecha), render: () => null },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (r) => r.clienteNombre, render: (r) => <>{r.clienteNombre}<span className="dato-menor">{r.tipo === "R2" ? "Por su concurso" : "Incobrable"}</span></> },
    { clave: "facturas", titulo: "De las facturas", valor: (r) => r.facturas.map((f) => f.numero).join(", "), render: (r) => <span className="mono">{r.facturas.map((f) => f.numero).join(", ")}</span> },
    { clave: "iva", titulo: "IVA", numerica: true, valor: (r) => r.cuota, render: (r) => <><strong>{dineroEn(r.divisa).dinero(r.cuota)}</strong>{r.quedaCuota < r.cuota && <span className="dato-menor">{r.quedaCuota === 0 ? "Repercutido de nuevo" : `Quedan ${dineroEn(r.divisa).dinero(r.quedaCuota)}`}</span>}</> },
    { clave: "hacienda", titulo: "Hacienda", valor: (r) => r.comunicacion?.fecha ?? "", render: (r) => (r.comunicacion ? <>{fecha(r.comunicacion.fecha)}{r.comunicacion.justificante && <span className="dato-menor mono">{r.comunicacion.justificante}</span>}</> : <span className={hoy > r.comunicarHasta ? "mal" : undefined}>Hasta el {fecha(r.comunicarHasta)}</span>) },
    { clave: "falta", titulo: "Qué falta", filtro: false, valor: (r) => faltaPorHacer(r, hoy)?.texto ?? "", render: (r) => { const f = faltaPorHacer(r, hoy); return f ? <span className={f.urge ? "mal" : undefined}>{f.texto}</span> : ""; } },
    ...(puede ? [{
      clave: "acciones", titulo: "", render: (r: RecuperacionIva) => (
        <span className="acciones-lista">
          {!r.enviadaEn && <button type="button" className="btn small secondary" onClick={() => setDialogo({ que: "enviar", de: r })}>Enviar</button>}
          <button type="button" className="btn small secondary" onClick={() => setDialogo({ que: "comunicar", de: r })}>{r.comunicacion ? "Comunicada" : "Anotar comunicación"}</button>
          {r.queda > 0 && <button type="button" className="btn small secondary" onClick={() => setDialogo({ que: "volver", de: r })}>Volver a repercutir</button>}
        </span>
      ),
    }] : []),
  ];
  return (
    <>
      <div className="tarjeta-lista">
        <DataTable nombres={["rectificativa", "rectificativas"]} exportarComo="iva-recuperado" columnas={columnas} filas={lista} claveFila={(r) => r.id} vacio="Todavía no se ha recuperado el IVA de ninguna factura." />
      </div>
      {dialogo?.que === "comunicar" && <Comunicar de={dialogo.de} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
      {dialogo?.que === "volver" && <VolverARepercutir recuperacion={dialogo.de} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
      {dialogo?.que === "enviar" && <EnviarDocumento que={`la rectificativa ${dialogo.de.numero}`} ruta={`/facturas/${dialogo.de.id}`} onCerrar={() => setDialogo(null)} onEnviado={hecho} />}
    </>
  );
}

/** Cuándo se le comunicó a Hacienda, que es lo que hace que valga. */
function Comunicar({ de: r, onHecho, onCerrar }: { de: RecuperacionIva; onHecho: () => void; onCerrar: () => void }) {
  const toast = useToast();
  const [dia, setDia] = useState(r.comunicacion?.fecha ?? hoyIso());
  const [justificante, setJustificante] = useState(r.comunicacion?.justificante ?? "");
  async function guardar() {
    await api.put(`/iva-impagados/recuperaciones/${r.id}/comunicacion`, { fecha: dia || null, justificante: dia ? justificante.trim() || null : null });
    toast(dia ? "Comunicación anotada." : "Comunicación quitada.", "ok");
    onHecho();
  }
  return (
    <Modal titulo={`Comunicación a Hacienda de la ${r.numero}`} onGuardar={guardar} onCerrar={onCerrar}>
      <p>Se presenta con el modelo 952 en la sede de la Agencia Tributaria, hasta el <strong>{fecha(r.comunicarHasta)}</strong>, con una copia de la rectificativa{r.tipo === "R3" && " y de lo que demuestra que se ha reclamado el cobro"}.</p>
      <div className="rejilla">
        <Campo etiqueta="Presentada el" id="co_fecha" ancho={3}><input id="co_fecha" type="date" min={r.fecha} max={hoyIso()} value={dia} onChange={(e) => setDia(e.target.value)} /></Campo>
        <Campo etiqueta="Número del justificante" id="co_justificante" ancho={3}><input id="co_justificante" className="mono" maxLength={60} value={justificante} onChange={(e) => setJustificante(e.target.value)} /></Campo>
      </div>
    </Modal>
  );
}
