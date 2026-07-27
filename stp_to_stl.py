"""
STP to STL Converter Script
This script converts STEP (.stp/.step) files to STL format using Python
"""
import subprocess
import sys
import os

def convert_step_to_stl(input_file, output_file):
    """
    Convert STEP file to STL using available CAD tools
    """
    # Method 1: Try FreeCAD (if installed)
    try:
        import FreeCAD
        import Import
        import Mesh

        # Load STEP file
        doc = FreeCAD.newDocument()
        Import.insert(input_file, doc.Name)

        # Export to STL
        objects = doc.Objects
        mesh = Mesh.Mesh()
        for obj in objects:
            if obj.isDerivedFrom('Part::Feature'):
                obj_mesh = Mesh.Mesh(obj.Shape.tessellate(0.1))
                mesh.addMesh(obj_mesh)

        mesh.write(output_file)
        FreeCAD.closeDocument(doc.Name)
        return True
    except ImportError:
        pass
    except Exception as e:
        print(f"FreeCAD conversion failed: {e}", file=sys.stderr)

    # Method 2: Try pythonocc (if available)
    try:
        from OCC.Core.STEPControl import STEPControl_Reader
        from OCC.Core.STEPControl import STEPControl_AsIs
        from OCC.Core.IFSelect import IFSelect_RetDone, IFSelect_ItemsByEntity
        from OCC.Core.Mesh import BRepMesh_IncrementalMesh
        from OCC.Core.StlAPI import StlAPI_Writer

        # Read STEP file
        step_reader = STEPControl_Reader()
        status = step_reader.ReadFile(input_file)

        if status == IFSelect_RetDone:
            step_reader.TransferRoots()
            shape = step_reader.OneShape()

            # Mesh the shape
            mesh = BRepMesh_IncrementalMesh(shape, 0.1)

            # Write STL
            stl_writer = StlAPI_Writer()
            stl_writer.Write(shape, output_file)
            return True
    except ImportError:
        pass
    except Exception as e:
        print(f"PythonOCC conversion failed: {e}", file=sys.stderr)

    # Method 3: Try stl file writer library
    try:
        import ezdxf
        import numpy as np

        # Read STEP - this is limited, but we'll try
        # Note: ezdxf doesn't fully support STEP, so we provide a message
        print("Direct STEP conversion not supported with available libraries", file=sys.stderr)
        return False
    except ImportError:
        pass

    return False

if __name__ == "__main__":
    if len(sys.argv) != 3:
        print("Usage: stp_to_stl.py <input.stp> <output.stl>", file=sys.stderr)
        sys.exit(1)

    input_path = sys.argv[1]
    output_path = sys.argv[2]

    if not os.path.exists(input_path):
        print(f"Input file not found: {input_path}", file=sys.stderr)
        sys.exit(1)

    success = convert_step_to_stl(input_path, output_path)

    if success:
        print(f"Successfully converted {input_path} to {output_path}")
        sys.exit(0)
    else:
        print("Conversion failed. Please install FreeCAD or pythonocc-core.", file=sys.stderr)
        sys.exit(1)
