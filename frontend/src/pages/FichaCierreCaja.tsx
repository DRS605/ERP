import { useCallback, useEffect, useState } from "react";
import { DataTable, type Columna } from "../components/DataTable";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { ApunteDeCaja, CerrarCaja, CorregirFondo } from "../components/DialogosCaja";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Enlace } from "../components/Enlace";
import { Campo, Ficha } from "../components/Ficha";
import { Arqueo, Cajon, Desglose, VentasDeCaja } from "../components/TurnoDeCaja";
import { textoDiferencia, type CobroDeCaja, type TurnoCaja } from "../lib/cajas";
import { api } from "../lib/cliente";
import { eur, fechaHora } from "../lib/format";
import { imprimirRollo } from "../lib/imprimirRollo";
import { descargarListado } from "../lib/listadoTerceros";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

const COBROS: Columna<CobroDeCaja>[] = [
  { clave: "hora", titulo: "Cuándo", valor: (c) => c.en, render: (c) => fechaHora(c.en) },
  { clave: "documento", titulo: "Documento", valor: (c) => c.documento, render: (c) => (c.esGasto ? c.documento : <Enlace a={`/facturas/${c.documentoId}`} className="mono entero">{c.documento}</Enlace>) },
  { clave: "tercero", titulo: "Quién", valor: (c) => c.tercero ?? "", render: (c) => c.tercero ?? "" },
  { clave: "que", titulo: "Qué es", filtro: "opciones", valor: (c) => queEs(c), render: (c) => queEs(c) },
  { clave: "metodo", titulo: "Forma de pago", filtro: "opciones", valor: (c) => c.metodo, render: (c) => c.metodo },
  { clave: "importe", titulo: "Importe", numerica: true, valor: (c) => c.importe, suma: (n) => eur(n), render: (c) => eur(c.importe) },
];
const queEs = (c: CobroDeCaja) => (c.esGasto ? "Pago de un gasto" : c.importe < 0 ? "Devolución" : "Cobro");

/** Un cierre de caja, o cómo va la que sigue abierta: el arqueo, lo vendido y cada cobro. */
export function FichaCierreCaja({ id, onCerrar, onCambio }: { id: string; onCerrar: () => void; onCambio: () => void }) {
  const toast = useToast();
  const [turno, setTurno] = useState<TurnoCaja | null>(null);
  const [error, setError] = useState("");
  const [nota, setNota] = useState("");
  const [dialogo, setDialogo] = useState<"apunte" | "fondo" | "cerrar" | "reabrir" | null>(null);
  const poner = useCallback((t: TurnoCaja) => { setTurno(t); setNota(t.nota ?? ""); }, []);
  useEffect(() => { api.get<TurnoCaja>(`/cajas/cierres/${id}`).then(poner).catch((e: Error) => setError(e.message)); }, [id, poner]);
  const hecho = (t: TurnoCaja, mensaje?: string) => { poner(t); setDialogo(null); onCambio(); if (mensaje) toast(mensaje, "ok"); };
  const cobra = sesion.tienePermiso("cobro.registrar");

  if (!turno) {
    return <Ficha titulo="Cierre de caja" soloLectura onGuardar={() => undefined} onCerrar={onCerrar} pestanas={[{ id: "arqueo", titulo: "Arqueo", contenido: error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p> }]} />;
  }
  const t = turno;
  const abierta = t.cerradoEn === null;
  const quitar = (apunte: string) => void api.del<TurnoCaja>(`/cajas/${t.cajaId}/turno/apuntes/${apunte}`).then((r) => hecho(r)).catch((e: Error) => toast(e.message, "err"));

  return (
    <>
      <Ficha titulo={`${t.caja}, cierre ${t.numero}`} sigueAbierta soloLectura={!cobra} onCerrar={onCerrar}
        onGuardar={async () => { poner(await api.put<TurnoCaja>(`/cajas/cierres/${t.id}/nota`, { nota: nota.trim() || null })); onCambio(); toast("Nota guardada.", "ok"); }}
        principal={cobra && abierta ? { texto: "Cerrar la caja", onHacer: () => setDialogo("cerrar") } : undefined}
        subtitulo={abierta ? <span className="pill ok">Sigue abierta</span> : <><span>{fechaHora(t.cerradoEn)}</span><span className={`pill ${t.diferencia ? "err" : "ok"}`}>{textoDiferencia(t.diferencia ?? 0, eur)}</span></>}
        acciones={
          <>
            {t.sePuedeReabrir && sesion.tienePermiso("caja.gestionar") && <button type="button" className="btn small terciario" onClick={() => setDialogo("reabrir")}>Volver a abrir</button>}
            {cobra && abierta && <button type="button" className="btn small terciario" onClick={() => setDialogo("fondo")}>Corregir el fondo</button>}
            {cobra && abierta && <button type="button" className="btn small secondary" onClick={() => setDialogo("apunte")}>Entrada o salida</button>}
            <button type="button" className="btn small terciario" onClick={() => void imprimirRollo(t.id, "cierre").catch((e: Error) => toast(e.message, "err"))}>Imprimir en ticket</button>
            <button type="button" className="btn small secondary" onClick={() => void descargarListado(`/cajas/cierres/${t.id}/pdf`, `Cierre-${t.caja}-${t.numero}.pdf`).catch((e: Error) => toast(e.message, "err"))}>PDF</button>
          </>
        }
        pestanas={[
          {
            id: "arqueo", titulo: "Arqueo",
            contenido: (
              <>
                <DatosDocumento datos={[["Abierta", `${fechaHora(t.abiertoEn)} · ${t.abiertoPor}`], ["Cerrada", t.cerradoEn && `${fechaHora(t.cerradoEn)} · ${t.cerradoPor}`]]} />
                {t.aCiegas && <p className="nota-campo" role="note">Esta caja se cierra a ciegas: lo que debería haber se ve al cerrarla.</p>}
                <div className="dos-tablas">
                  <section><h3 className="seccion-ficha">{abierta ? "Por forma de pago" : "Lo contado"}</h3><Arqueo turno={t} /></section>
                  <section><h3 className="seccion-ficha">Dinero del cajón</h3><Cajon turno={t} onQuitar={cobra && abierta ? quitar : undefined} /></section>
                </div>
                <Desglose turno={t} />
                <div className="rejilla nota-cierre"><Campo etiqueta="Nota" id="fc_nota" ancho={6}><textarea id="fc_nota" rows={2} maxLength={1000} readOnly={!cobra} value={nota} onChange={(e) => setNota(e.target.value)} /></Campo></div>
              </>
            ),
          },
          { id: "ventas", titulo: "Ventas", contenido: <VentasDeCaja turno={t} /> },
          {
            id: "cobros", titulo: `Cobros${t.cobros.length ? ` (${t.cobros.length})` : ""}`,
            contenido: t.aCiegas ? <p className="vacio-ficha">Se ven cuando se cierre la caja.</p> : <DataTable columnas={COBROS} filas={t.cobros} nombres={["cobro", "cobros"]} exportarComo={`cobros-caja-${t.numero}`} claveFila={(c) => c.id} vacio="No se ha cobrado ni pagado nada." />,
          },
          ...(t.anotaciones.length > 0 ? [{
            id: "cambios", titulo: "Cambios",
            contenido: <ul className="anotaciones-caja">{t.anotaciones.map((a) => <li key={`${a.en}${a.texto}`}>{a.texto}<span className="dato-menor">{fechaHora(a.en)} · {a.quien}</span></li>)}</ul>,
          }] : []),
        ]} />
      {dialogo === "apunte" && <ApunteDeCaja cajaId={t.cajaId} onCerrar={() => setDialogo(null)} onHecho={(r) => hecho(r)} />}
      {dialogo === "fondo" && <CorregirFondo turno={t} onCerrar={() => setDialogo(null)} onHecho={(r) => hecho(r)} />}
      {dialogo === "cerrar" && <CerrarCaja caja={{ id: t.cajaId, nombre: t.caja }} onCerrar={() => setDialogo(null)} onHecho={(r) => hecho(r)} />}
      {dialogo === "reabrir" && (
        <DialogoMotivo titulo={`Volver a abrir el cierre ${t.numero}`} textoAceptar="Volver a abrir" onCancelar={() => setDialogo(null)} onAceptar={async (motivo) => hecho(await api.post<TurnoCaja>(`/cajas/cierres/${t.id}/reabrir`, { motivo }), "La caja vuelve a estar abierta.")}>
          Se borra lo que se contó y hay que cerrarla otra vez. Queda escrito quién lo hace y por qué.
        </DialogoMotivo>
      )}
    </>
  );
}
