import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { ESTANDAR, IMPRESOS, impreso, terceroDe, type AsignacionDiseno, type DisenoResumen, type TipoImpreso } from "../lib/disenosImpresos";
import { textoSerie, type Serie } from "../lib/series";
import { useToast } from "../lib/toast";
import { BuscadorCliente } from "./BuscadorCliente";
import { BuscadorProveedor } from "./BuscadorProveedor";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";

/** Desplegable de los diseños de un documento. Los que tienen algo que corregir no se pueden asignar. */
export function SelectorDiseno({ id, tipo, disenos, valor, onCambio, vacio, etiqueta, disabled }: {
  id?: string; tipo: TipoImpreso; disenos: DisenoResumen[]; valor: string; onCambio: (v: string) => void; /** Qué pasa si no se elige. Sin él, hay que elegir uno. */ vacio?: string; etiqueta?: string; disabled?: boolean;
}) {
  const suyos = disenos.filter((d) => d.tipo === tipo);
  return (
    <select id={id} aria-label={etiqueta} disabled={disabled} value={valor} onChange={(e) => onCambio(e.target.value)}>
      {vacio !== undefined && <option value="">{vacio}</option>}
      <option value={ESTANDAR}>Estándar</option>
      {suyos.map((d) => <option key={d.id} value={d.id} disabled={!d.correcto}>{d.correcto ? d.nombre : `${d.nombre}: pendiente de corregir`}</option>)}
    </select>
  );
}

/** Con qué diseño se imprime cada documento: el de la empresa y las excepciones por serie, por cliente y por proveedor. */
export function AsignacionDisenos({ disenos, tipo: soloTipo, disenoId, onCambio }: { disenos: DisenoResumen[]; /** Solo los de un documento. */ tipo?: TipoImpreso; /** El que se está asignando. */ disenoId?: string; onCambio?: () => void }) {
  const toast = useToast();
  const [asignadas, setAsignadas] = useState<AsignacionDiseno[] | null>(null);
  const [series, setSeries] = useState<Serie[]>([]);
  const [error, setError] = useState("");
  const [tipo, setTipo] = useState<TipoImpreso>(soloTipo ?? "Factura");
  const [porTercero, setPorTercero] = useState(false);
  const [elegido, setElegido] = useState(disenoId ?? "");
  const leer = useCallback(() => api.get<AsignacionDiseno[]>("/disenos-impresos/asignaciones").then((l) => setAsignadas(Array.isArray(l) ? l : [])).catch((e: Error) => setError(e.message)), []);
  useEffect(() => void leer(), [leer]);
  useEffect(() => { api.get<Serie[]>("/series").then((l) => setSeries(Array.isArray(l) ? l : [])).catch(() => undefined); }, []);

  async function asignar(que: { tipo: TipoImpreso; serieId?: string | null; clienteId?: string | null; proveedorId?: string | null; diseno: string }) {
    try {
      await api.put("/disenos-impresos/asignaciones", {
        tipo: que.tipo, serieId: que.serieId ?? null, clienteId: que.clienteId ?? null, proveedorId: que.proveedorId ?? null, disenoId: que.diseno === ESTANDAR || !que.diseno ? null : que.diseno, quitar: !que.diseno,
      });
      toast(que.diseno ? "Diseño asignado." : "Asignación retirada.", "ok");
      await leer();
      onCambio?.();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }

  if (!asignadas) return error ? <p className="aviso error" role="alert">{error}</p> : <p className="muted">Cargando…</p>;
  const tipos = IMPRESOS.filter((i) => !soloTipo || i.tipo === soloTipo);
  const excepciones = asignadas.filter((a) => a.ambito !== "Empresa" && (!soloTipo || a.tipo === soloTipo));
  const deEseTipo = series.filter((s) => s.activa && (impreso(tipo).series as readonly string[]).includes(s.tipoDocumento) && !excepciones.some((a) => a.serieId === s.id));
  const tercero = terceroDe(tipo);
  const titulo = soloTipo ? (tercero === "Cliente" ? "Series y clientes" : "Series y proveedores") : "Series, clientes y proveedores";
  const listo = !!elegido && (elegido === ESTANDAR || disenos.some((d) => d.id === elegido && d.tipo === tipo));
  return (
    <div className="asignacion-disenos">
      <h3 className="seccion-ficha">Empresa</h3>
      <div className="rejilla">
        {tipos.map((i) => (
          <Campo key={i.tipo} etiqueta={i.nombre} id={`asd_${i.tipo}`} ancho={3}>
            <SelectorDiseno id={`asd_${i.tipo}`} tipo={i.tipo} disenos={disenos} valor={asignadas.find((a) => a.ambito === "Empresa" && a.tipo === i.tipo)?.disenoId ?? ESTANDAR}
              onCambio={(v) => void asignar({ tipo: i.tipo, diseno: v === ESTANDAR ? "" : v })} />
          </Campo>
        ))}
      </div>
      <h3 className="seccion-ficha">{titulo}</h3>
      {excepciones.length > 0 && (
        <table className="tabla-ficha" aria-label={titulo}>
          <thead><tr>{!soloTipo && <th>Documento</th>}<th>Ámbito</th><th>Titular</th><th>Diseño</th><th aria-label="Acciones" /></tr></thead>
          <tbody>
            {excepciones.map((a) => {
              const titular = a.ambito === "Cliente" ? a.cliente ?? "Eliminado" : a.ambito === "Proveedor" ? a.proveedor ?? "Eliminado" : a.serie || "Sin prefijo";
              const ficha = a.ambito === "Cliente" ? `/clientes/${a.clienteId}?pestana=empresa` : a.ambito === "Proveedor" ? `/proveedores/${a.proveedorId}?pestana=empresa` : `/series/${a.serieId}`;
              return (
                <tr key={a.id}>
                  {!soloTipo && <td data-titulo="Documento">{impreso(a.tipo).nombre}</td>}
                  <td data-titulo="Ámbito">{a.ambito}</td>
                  <td data-titulo="Titular"><Enlace a={ficha} className={a.ambito === "Serie" ? "mono" : undefined}>{titular}</Enlace></td>
                  <td data-titulo="Diseño"><SelectorDiseno tipo={a.tipo} disenos={disenos} etiqueta={`Diseño de ${titular}`} valor={a.disenoId ?? ESTANDAR} onCambio={(v) => void asignar({ ...a, diseno: v })} /></td>
                  <td className="acciones-fila"><button type="button" className="btn small ghost" aria-label={`Quitar la asignación de ${titular}`} onClick={() => void asignar({ ...a, diseno: "" })}>Quitar</button></td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
      <div className="rejilla">
        {!soloTipo && (
          <Campo etiqueta="Documento" id="asd_tipo"><select id="asd_tipo" value={tipo} onChange={(e) => { setTipo(e.target.value as TipoImpreso); setElegido(""); }}>{IMPRESOS.map((i) => <option key={i.tipo} value={i.tipo}>{i.nombre}</option>)}</select></Campo>
        )}
        {!disenoId && <Campo etiqueta="Diseño" id="asd_diseno"><SelectorDiseno id="asd_diseno" tipo={tipo} disenos={disenos} valor={elegido} onCambio={setElegido} vacio="Sin seleccionar" /></Campo>}
        <Campo etiqueta="Ámbito" id="asd_ambito"><select id="asd_ambito" value={porTercero ? tercero : "Serie"} onChange={(e) => setPorTercero(e.target.value !== "Serie")}><option value="Serie">Serie</option><option value={tercero}>{tercero}</option></select></Campo>
        <Campo etiqueta={porTercero ? tercero : "Serie"} id="asd_titular" ancho={3}>
          {!listo ? <input id="asd_titular" disabled />
            : porTercero && tercero === "Cliente" ? <BuscadorCliente key={asignadas.length} id="asd_titular" onElegir={(c) => void asignar({ tipo, clienteId: c.id, diseno: elegido })} />
            : porTercero ? <BuscadorProveedor key={asignadas.length} id="asd_titular" onElegir={(p) => void asignar({ tipo, proveedorId: p.id, diseno: elegido })} />
            : (
              <select id="asd_titular" value="" onChange={(e) => { if (e.target.value) void asignar({ tipo, serieId: e.target.value, diseno: elegido }); }}>
                <option value="">{deEseTipo.length > 0 ? "Sin seleccionar" : "Sin series disponibles"}</option>
                {deEseTipo.map((s) => <option key={s.id} value={s.id}>{textoSerie(s)}</option>)}
              </select>
            )}
        </Campo>
      </div>
    </div>
  );
}
