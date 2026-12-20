// Subcuenta contable de un cliente, proveedor o acreedor dentro de su ficha (pestaña Fiscal).
//
// En contabilidad simple todos los terceros de un tipo comparten la cuenta raíz (430, 400, 410) y aquí
// solo se enseña. En contabilidad completa cada uno tiene la suya: se propone la siguiente libre, se
// puede escribir otra y se asigna al guardar la ficha (PUT /contabilidad/subcuenta).
import { useCallback, useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo } from "./Ficha";

export type TipoTerceroContable = "Cliente" | "Proveedor" | "Acreedor";

interface SubcuentaApi {
  tipo: string;
  terceroId: string;
  cuentaCodigo: string;
  individual: boolean;
}

/** Grupo del PGC de cada tipo: una raíz personalizada siempre empieza por él (4300 empieza por 430). */
const GRUPO_PGC: Record<TipoTerceroContable, string> = { Cliente: "430", Proveedor: "400", Acreedor: "410" };

const NOMBRE_PLURAL: Record<TipoTerceroContable, string> = { Cliente: "clientes", Proveedor: "proveedores", Acreedor: "acreedores" };

const esSubcuenta = (r: unknown): r is SubcuentaApi =>
  !!r && typeof r === "object" && !Array.isArray(r) && typeof (r as SubcuentaApi).cuentaCodigo === "string";

export interface EstadoSubcuenta {
  /** Hay contabilidad que enseñar (el usuario la puede ver). */
  disponible: boolean;
  /** Contabilidad completa: cada tercero con su subcuenta. */
  completo: boolean;
  /** Se puede cambiar (contabilidad completa y permiso de gestionarla). */
  editable: boolean;
  /** La que tiene hoy el tercero (null si aún no tiene). */
  asignada: string | null;
  /** La siguiente libre de su tipo (o la raíz común en contabilidad simple). */
  propuesta: string;
  valor: string;
  tipo: TipoTerceroContable;
  setValor: (v: string) => void;
  /** Error que impide guardar (con la pestaña donde está), o null. */
  revisar: () => { mensaje: string; pestana: string } | null;
  /** Asigna la subcuenta al tercero ya guardado, si hay algo que asignar. */
  guardar: (terceroId: string, nombre: string, nombreAnterior?: string) => Promise<void>;
}

/**
 * Estado de la subcuenta del tercero: la asignada, la propuesta para su tipo y lo escrito. Si cambia el
 * tipo (un proveedor que pasa a acreedor) y su subcuenta no es de ese grupo, se propone la del nuevo.
 */
export function useSubcuentaTercero(tipo: TipoTerceroContable, terceroId: string | null | undefined, pestana = "fiscal"): EstadoSubcuenta {
  const [disponible, setDisponible] = useState(false);
  const [completo, setCompleto] = useState(false);
  const [asignada, setAsignada] = useState<string | null>(null);
  const [propuesta, setPropuesta] = useState("");
  const [valor, setValorInterno] = useState("");
  const editado = useRef(false);
  const cargadoId = useRef<string | null | undefined>(undefined);
  const asignadaRef = useRef<string | null>(null);
  const puedeGestionar = sesion.tienePermiso("contabilidad.gestionar");

  useEffect(() => {
    let vigente = true;
    const mismoTercero = cargadoId.current === (terceroId ?? null);
    (async () => {
      try {
        const siguiente = await api.get<unknown>(`/contabilidad/subcuenta-siguiente?tipo=${tipo}`);
        if (!vigente) return;
        if (!esSubcuenta(siguiente)) {
          setDisponible(false);
          return;
        }
        if (!siguiente.individual) {
          // Contabilidad simple: la raíz común, solo para verla.
          setDisponible(true);
          setCompleto(false);
          setAsignada(null);
          setPropuesta(siguiente.cuentaCodigo);
          setValorInterno(siguiente.cuentaCodigo);
          return;
        }
        let suya = mismoTercero ? asignadaRef.current : null;
        if (terceroId && !mismoTercero) {
          const actual = await api.get<unknown>(`/contabilidad/subcuenta?tipo=${tipo}&terceroId=${terceroId}`).catch(() => null);
          if (!vigente) return;
          suya = esSubcuenta(actual) && actual.individual ? actual.cuentaCodigo : null;
        }
        cargadoId.current = terceroId ?? null;
        asignadaRef.current = suya;
        setDisponible(true);
        setCompleto(true);
        setAsignada(suya);
        setPropuesta(siguiente.cuentaCodigo);
        if (!editado.current) {
          // La suya si es de su grupo; si no (o no tiene), la siguiente de su tipo.
          setValorInterno(suya && suya.startsWith(GRUPO_PGC[tipo]) ? suya : siguiente.cuentaCodigo);
        }
      } catch {
        if (vigente) setDisponible(false);
      }
    })();
    return () => {
      vigente = false;
    };
  }, [tipo, terceroId]);

  const setValor = useCallback((v: string) => {
    editado.current = true;
    setValorInterno(v);
  }, []);

  const editable = disponible && completo && puedeGestionar;

  function revisar() {
    if (!editable) return null;
    const v = valor.trim();
    if (v !== "" && !/^\d+$/.test(v)) return { mensaje: "La subcuenta contable solo lleva dígitos.", pestana };
    if (v.length > 12) return { mensaje: "La subcuenta contable tiene como mucho 12 dígitos.", pestana };
    return null;
  }

  async function guardar(id: string, nombre: string, nombreAnterior?: string) {
    if (!editable) return;
    const v = valor.trim();
    const cambia = v !== "" && v !== asignada;
    const renombra = !!asignada && v === asignada && nombreAnterior !== undefined && nombreAnterior.trim() !== nombre.trim();
    // Sin subcuenta propia y sin escribir otra: se asigna la siguiente libre al guardar (la propuesta pudo
    // ocuparse mientras la ficha estaba abierta, así que se deja numerar al servidor).
    const sinAsignar = !asignada && (v === "" || (!editado.current && v === propuesta));
    if (!cambia && !renombra && !sinAsignar) return;
    const r = await api.put<unknown>("/contabilidad/subcuenta", {
      tipo,
      terceroId: id,
      nombre,
      cuentaPreferida: sinAsignar ? null : v,
    });
    if (esSubcuenta(r)) {
      asignadaRef.current = r.individual ? r.cuentaCodigo : null;
      cargadoId.current = id;
      setAsignada(asignadaRef.current);
      setValorInterno(r.cuentaCodigo);
      editado.current = false;
    }
  }

  return { disponible, completo, editable, asignada, propuesta, valor, tipo, setValor, revisar, guardar };
}

/** Campo «Subcuenta contable» de la pestaña Fiscal, con una línea que dice qué pasará al guardar. */
export function CampoSubcuenta({ subcuenta, prefijo, error }: { subcuenta: EstadoSubcuenta; prefijo: string; error?: string | null }) {
  if (!subcuenta.disponible) return null;
  const { completo, editable, asignada, valor, tipo } = subcuenta;
  const v = valor.trim();
  let nota: string | null = null;
  if (!completo) nota = `Contabilidad simple: todos los ${NOMBRE_PLURAL[tipo]} van a la ${valor}.`;
  else if (!asignada) nota = editable ? "Se le asigna al guardar." : "Aún no tiene subcuenta propia.";
  else if (v !== "" && v !== asignada) nota = `Pasa de la ${asignada} a la ${v} al guardar; la ${asignada} se queda en el plan con sus apuntes.`;
  else if (!editable) nota = "Solo quien gestiona la contabilidad puede cambiarla.";
  const id = `${prefijo}_subcuenta`;
  return (
    <>
      <Campo etiqueta="Subcuenta contable" id={id} error={error}>
        <input
          id={id}
          className="mono"
          inputMode="numeric"
          value={valor}
          readOnly={!editable}
          aria-describedby={nota ? `${id}-nota` : undefined}
          onChange={(e) => subcuenta.setValor(e.target.value)}
        />
      </Campo>
      {nota && (
        <div className="campo ancho-4 campo-nota">
          <p className="nota-campo" id={`${id}-nota`}>{nota}</p>
        </div>
      )}
    </>
  );
}
