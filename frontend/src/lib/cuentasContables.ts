// Cuentas contables de un artículo o una familia en la empresa activa: de cada uso (ventas, compras, sus devoluciones, las
// existencias y el consumo interno), una general y, en ventas y compras, las excepciones para un tipo de cliente o proveedor. Lo que falta se
// hereda de la familia más cercana. Con ellas va su centro de coste por defecto, que se hereda igual.
import { useEffect, useRef, useState, type SetStateAction } from "react";
import { api } from "./cliente";
import { sesion } from "./sesion";
import { useCentrosCoste } from "./centrosCoste";

export type UsoCuenta = "Ventas" | "DevolucionVentas" | "Compras" | "DevolucionCompras" | "Existencias" | "VariacionExistencias" | "Consumo";

export interface CuentaContable {
  uso: UsoCuenta;
  /** Tipo de cliente o proveedor para el que es; null = para todos. */
  tipoTercero: string | null;
  cuenta: string;
}
export interface CuentaHeredada extends CuentaContable {
  /** Quién la pone: una familia, o la plantilla de la variante. */
  origen: string;
}
/** Un centro de coste por defecto y, si se hereda, de quién. */
export interface CentroDeNivel { id: string; texto: string; activo: boolean; origen?: string | null }
export interface CuentasContables {
  cuentas: CuentaContable[];
  heredadas: CuentaHeredada[];
  centroCosteId?: string | null;
  centroCoste?: CentroDeNivel | null;
  centroHeredado?: CentroDeNivel | null;
}
/** Cuenta para elegir: del plan de la empresa o del PGC (esas se dan de alta al contabilizar). */
export interface CuentaElegible {
  codigo: string;
  nombre: string;
  enPlan: boolean;
}

export interface UsoContable {
  valor: UsoCuenta;
  nombre: string;
  /** De quién son los tipos con cuenta propia; las de almacén son iguales para todos. */
  lado: "cliente" | "proveedor" | "almacen";
  /** Uso cuya cuenta lleva si no tiene la suya (una devolución, la de la venta o la compra). */
  siNo?: UsoCuenta;
  /** Comienzos de cuenta del PGC de los que se propone, por orden. */
  grupos: string[];
}
export const USOS_CUENTA: UsoContable[] = [
  { valor: "Ventas", nombre: "Ventas", lado: "cliente", grupos: ["7"] },
  { valor: "DevolucionVentas", nombre: "Devoluciones de ventas", lado: "cliente", siNo: "Ventas", grupos: ["7"] },
  { valor: "Compras", nombre: "Compras", lado: "proveedor", grupos: ["6", "3", "2"] },
  { valor: "DevolucionCompras", nombre: "Devoluciones de compras", lado: "proveedor", siNo: "Compras", grupos: ["6", "3", "2"] },
  { valor: "Existencias", nombre: "Existencias", lado: "almacen", grupos: ["3"] },
  { valor: "VariacionExistencias", nombre: "Variación de existencias", lado: "almacen", grupos: ["61", "71"] },
  { valor: "Consumo", nombre: "Consumo interno", lado: "almacen", grupos: ["60", "62", "64", "65", "67"] },
];
export const usoContable = (uso: UsoCuenta) => USOS_CUENTA.find((u) => u.valor === uso) as UsoContable;

/** ¿Es una cuenta de existencias? El grupo 3 salvo el deterioro (39). */
export const esDeExistencias = (cuenta: string) => /^3[0-8]\d/.test(cuenta);
/** Cuentas del plan que se proponen para un uso, en el orden de sus grupos. */
export const elegiblesPara = (uso: UsoContable, plan: CuentaElegible[]) =>
  uso.grupos.flatMap((g) => plan.filter((c) => c.codigo.startsWith(g) && (g !== "3" || esDeExistencias(c.codigo))));

/** Cuenta de existencias de cada clase de artículo en el PGC, si ni él ni su familia tienen una. */
const POR_CLASE: Record<string, string> = { Mercaderia: "300", MateriaPrima: "310", Otros: "325", Envase: "327", Semielaborado: "340", ProductoTerminado: "350" };
export const existenciasPorClase = (clase: string): string | undefined => POR_CLASE[clase];
/** La de variación que el PGC empareja con una de existencias (300 con 610, 310 con 611, 350 con 712…). */
export const variacionDe = (cuenta: string) => ({ "1": "611", "2": "612", "3": "710", "4": "711", "5": "712", "6": "713" })[cuenta[1]] ?? "610";

/** Una fila del formulario: la general de su uso o una excepción para un tipo. */
export interface FilaCuentaContable {
  clave: string;
  uso: UsoCuenta;
  excepcion: boolean;
  tipoTercero: string;
  cuenta: string;
}

let claves = 0;
export const filaExcepcion = (uso: UsoCuenta, tipoTercero = "", cuenta = ""): FilaCuentaContable => ({ clave: `c${++claves}`, uso, excepcion: true, tipoTercero, cuenta });

/** Las filas del formulario: la general de cada uso (aunque esté vacía) y, debajo, sus excepciones. */
export function filasCuentas(cuentas: CuentaContable[]): FilaCuentaContable[] {
  return USOS_CUENTA.flatMap((u) => {
    const suyas = cuentas.filter((c) => c.uso === u.valor);
    const general = suyas.find((c) => !c.tipoTercero);
    return [
      { clave: u.valor, uso: u.valor, excepcion: false, tipoTercero: "", cuenta: general?.cuenta ?? "" },
      ...suyas.filter((c) => c.tipoTercero).map((c) => filaExcepcion(u.valor, c.tipoTercero ?? "", c.cuenta)),
    ];
  });
}

/** Lo que se guarda: las filas con algo escrito. */
export const cuerpoCuentas = (filas: FilaCuentaContable[]): CuentaContable[] =>
  filas
    .filter((f) => f.cuenta.trim() || (f.excepcion && f.tipoTercero))
    .map((f) => ({ uso: f.uso, tipoTercero: f.excepcion ? f.tipoTercero : null, cuenta: f.cuenta.trim() }));

/** Qué falta o sobra en las filas, o null si se pueden guardar. */
export function revisarCuentas(filas: FilaCuentaContable[]): string | null {
  const vistas = new Set<string>();
  for (const f of filas) {
    const cuenta = f.cuenta.trim();
    const que = usoContable(f.uso).nombre.toLowerCase();
    if (f.excepcion && !f.tipoTercero && cuenta) return `Elige para qué tipo es la cuenta ${cuenta} de ${que}, o quítala.`;
    if (f.excepcion && f.tipoTercero && !cuenta) return `Indica la cuenta de ${que} para «${f.tipoTercero}», o quita la fila.`;
    if (!cuenta) continue;
    if (!/^\d{3,12}$/.test(cuenta)) return `La cuenta de ${que} «${cuenta}» no es válida: han de ser de 3 a 12 dígitos.`;
    const clave = `${f.uso}|${f.tipoTercero.toLowerCase()}`;
    if (vistas.has(clave)) return `Hay dos cuentas de ${que} para «${f.tipoTercero}»: deja solo una.`;
    vistas.add(clave);
  }
  return null;
}

/** Lo que hereda quien cuelga de esta familia: las cuentas de ella y las que ella misma hereda. */
export function heredadasDe(origen: string, c: CuentasContables): CuentaHeredada[] {
  const propias = c.cuentas.map((x) => ({ ...x, origen }));
  // La variación va con su cuenta de existencias: la de una familia de más arriba no vale para otra cuenta.
  const conExistencias = propias.some((p) => p.uso === "Existencias");
  return [
    ...propias,
    ...c.heredadas.filter((h) => !propias.some((p) => p.uso === h.uso && p.tipoTercero === h.tipoTercero) && !(conExistencias && h.uso === "VariacionExistencias")),
  ];
}

/** El centro que hereda quien cuelga de esta familia: el de ella, si está activo, o el que ella hereda. */
export const centroHeredadoDe = (origen: string, c: CuentasContables): CentroDeNivel | null =>
  c.centroCoste?.activo ? { ...c.centroCoste, origen } : c.centroHeredado ?? null;

/**
 * Las excepciones que llegan de la familia y se aplican aquí: una cuenta general propia va por delante de todas las de la
 * familia, y una excepción propia, por delante de la de su mismo tipo.
 */
export function excepcionesHeredadas(filas: FilaCuentaContable[], heredadas: CuentaHeredada[], uso: UsoCuenta): CuentaHeredada[] {
  const suyas = filas.filter((f) => f.uso === uso && f.cuenta.trim());
  if (suyas.some((f) => !f.excepcion)) return [];
  return heredadas.filter((h) => h.uso === uso && h.tipoTercero && !suyas.some((f) => f.tipoTercero.toLowerCase() === h.tipoTercero?.toLowerCase()));
}

/** Nombre de una cuenta y si se dará de alta al contabilizar (también el de la cuenta de la que cuelga). */
export function describirCuenta(codigo: string, plan: CuentaElegible[]): { nombre: string; nueva: boolean } | null {
  const suya = plan.find((c) => c.codigo === codigo);
  if (suya) return { nombre: suya.nombre, nueva: !suya.enPlan };
  const madre = plan.filter((c) => codigo.startsWith(c.codigo)).sort((a, b) => b.codigo.length - a.codigo.length)[0];
  return madre ? { nombre: `${madre.nombre} (${madre.codigo})`, nueva: true } : null;
}

interface TipoTercero { id: string; nombre: string; ambito: string; activo?: boolean }

interface Opciones {
  recurso: "productos" | "familias";
  /** Artículo o familia; sin él (un alta) solo se ve lo que heredará. */
  id?: string;
  /** En un alta copiada, de quién se copian las cuentas. */
  copiaDe?: string;
  /** Familia de la que hereda en el formulario, y la que tiene guardada (si cambia, cambia lo que se hereda). */
  familia?: { id: string; nombre: string };
  familiaGuardada?: string | null;
  permiso?: string;
}

/** Estado de las cuentas contables de una ficha de artículo o familia: lo leído, lo escrito y cómo se guarda. */
export function useCuentasContables({ recurso, id, copiaDe, familia, familiaGuardada, permiso = "producto.gestionar" }: Opciones) {
  const [leidas, setLeidas] = useState<CuentasContables | null>(null);
  const [fallo, setFallo] = useState(false);
  const [filas, setFilasLeidas] = useState<FilaCuentaContable[]>(() => filasCuentas([]));
  // Lo escrito se conserva aunque lleguen las cuentas después (un alta cuyo guardado falló a medias, una lectura lenta).
  const editado = useRef(false);
  const [centro, setCentroLeido] = useState("");
  const [deFamilia, setDeFamilia] = useState<{ cuentas: CuentaHeredada[]; centro: CentroDeNivel | null }>({ cuentas: [], centro: null });
  const centros = useCentrosCoste();
  const [plan, setPlan] = useState<CuentaElegible[]>([]);
  const [tipos, setTipos] = useState<TipoTercero[]>([]);

  useEffect(() => {
    if (sesion.tienePermiso("contabilidad.leer")) {
      api.get<CuentaElegible[]>("/contabilidad/cuentas-articulo").then((l) => setPlan(Array.isArray(l) ? l : [])).catch(() => setPlan([]));
    }
    api.get<TipoTercero[]>("/tipos-tercero").then((l) => setTipos(Array.isArray(l) ? l : [])).catch(() => setTipos([]));
  }, []);

  useEffect(() => {
    setFallo(false);
    if (!id) return;
    let vigente = true;
    api.get<CuentasContables>(`/${recurso}/${id}/cuentas`)
      .then((c) => {
        if (!vigente || !Array.isArray(c?.cuentas)) return;
        setLeidas(c);
        if (editado.current) return;
        setFilasLeidas(filasCuentas(c.cuentas));
        setCentroLeido(c.centroCosteId ?? "");
      })
      .catch(() => vigente && setFallo(true));
    return () => {
      vigente = false;
    };
  }, [recurso, id]);

  useEffect(() => {
    if (id || !copiaDe) return;
    let vigente = true;
    api.get<CuentasContables>(`/${recurso}/${copiaDe}/cuentas`)
      .then((c) => {
        if (!vigente || editado.current || !(c?.cuentas?.length || c?.centroCosteId)) return;
        editado.current = true;
        setFilasLeidas(filasCuentas(c.cuentas ?? []));
        setCentroLeido(c.centroCoste?.activo ? c.centroCoste.id : "");
      })
      .catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [recurso, id, copiaDe]);

  // Con la familia guardada, lo que se hereda ya viene con las cuentas; con otra (o en un alta), se lee de ella.
  const otraFamilia = !id || (familia?.id ?? "") !== (familiaGuardada ?? "");
  const familiaId = familia?.id;
  const familiaNombre = familia?.nombre ?? "";
  useEffect(() => {
    setDeFamilia({ cuentas: [], centro: null });
    if (!otraFamilia || !familiaId) return;
    let vigente = true;
    api.get<CuentasContables>(`/familias/${familiaId}/cuentas`)
      .then((c) => vigente && Array.isArray(c?.cuentas) && setDeFamilia({ cuentas: heredadasDe(familiaNombre, c), centro: centroHeredadoDe(familiaNombre, c) }))
      .catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [otraFamilia, familiaId, familiaNombre]);

  const cambianCuentas = JSON.stringify(cuerpoCuentas(filas)) !== JSON.stringify(cuerpoCuentas(filasCuentas(leidas?.cuentas ?? [])));
  const cambiaCentro = centro !== (leidas?.centroCosteId ?? "");

  return {
    filas,
    setFilas(filas: SetStateAction<FilaCuentaContable[]>) {
      editado.current = true;
      setFilasLeidas(filas);
    },
    heredadas: otraFamilia ? deFamilia.cuentas : leidas?.heredadas ?? [],
    centro,
    setCentro(id: string) {
      editado.current = true;
      setCentroLeido(id);
    },
    centros,
    /** El centro guardado, con su nombre aunque ya no esté activo. */
    centroGuardado: leidas?.centroCoste ?? null,
    centroHeredado: otraFamilia ? deFamilia.centro : leidas?.centroHeredado ?? null,
    plan,
    tipos,
    fallo,
    /** Aún no se sabe qué cuentas tiene: no se enseñan ni se pueden cambiar. */
    cargando: !!id && !leidas && !fallo,
    puede: sesion.tienePermiso(permiso),
    cambia: cambianCuentas || cambiaCentro,
    revisar: () => (cambianCuentas ? revisarCuentas(filas) : null),
    /** Guarda las cuentas y el centro del artículo o familia ya guardado, si algo cambió (solo lo que cambió). */
    async guardar(idGuardado: string) {
      if (!cambianCuentas && !cambiaCentro) return;
      const c = await api.put<CuentasContables>(`/${recurso}/${idGuardado}/cuentas`, {
        ...(cambianCuentas ? { cuentas: cuerpoCuentas(filas) } : {}), ...(cambiaCentro ? { centroCosteId: centro || null } : {}),
      });
      if (Array.isArray(c?.cuentas)) {
        editado.current = false;
        setLeidas(c);
        setFilasLeidas(filasCuentas(c.cuentas));
        setCentroLeido(c.centroCosteId ?? "");
      }
    },
  };
}
export type EstadoCuentasContables = ReturnType<typeof useCuentasContables>;
