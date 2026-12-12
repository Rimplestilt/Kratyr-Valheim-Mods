#Requires -Version 5.1
param(
	[string]$ProfileDir = (Join-Path $env:APPDATA 'com.kesomannen.gale\valheim\profiles\1.0-modded')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$baselinePath = Join-Path $root 'bin\Release\net48\KratyrCompanions.dll'
$updatedPath = Join-Path $root 'bin\CreaturePlaytest\KratyrCompanions.dll'
$outputDir = Join-Path $root 'bin\Compatibility'
$cecil = Join-Path $ProfileDir 'BepInEx\core\Mono.Cecil.dll'
[void][Reflection.Assembly]::LoadFrom($cecil)

$baseline = [Mono.Cecil.ModuleDefinition]::ReadModule($baselinePath)
$updated = [Mono.Cecil.ModuleDefinition]::ReadModule($updatedPath)
try {
	$plugin = $baseline.GetType('Kratyr.Companions.Plugin')
	$pluginAttribute = $plugin.CustomAttributes | Where-Object { $_.AttributeType.FullName -eq 'BepInEx.BepInPlugin' }
	$version = $plugin.Fields | Where-Object { $_.Name -eq 'Version' }
	if ($pluginAttribute.ConstructorArguments[2].Value -cne '0.4.2' -or $version.Constant -cne '0.4.2') {
		throw 'A clean Companions 0.4.2 compatibility DLL is required in bin\Release\net48.'
	}

	$typeName = 'Kratyr.Companions.RecallContent'
	$target = $baseline.GetType($typeName)
	$source = $updated.GetType($typeName)
	$sourceField = $source.Fields | Where-Object { $_.Name -eq 'delayedSectorOwner' }
	$sourceWrapper = $source.Methods | Where-Object { $_.Name -eq 'SetDelayedSectorOwner' }
	if (!$sourceField -or !$sourceWrapper -or @($target.Fields | Where-Object Name -eq $sourceField.Name).Count -ne 0) {
		throw 'The ownership fix must be compiled in the separate CreaturePlaytest output first.'
	}
	$field = [Mono.Cecil.FieldDefinition]::new($sourceField.Name, $sourceField.Attributes, $baseline.ImportReference($sourceField.FieldType))
	$target.Fields.Add($field)
	$wrapper = [Mono.Cecil.MethodDefinition]::new($sourceWrapper.Name, $sourceWrapper.Attributes, $baseline.TypeSystem.Void)
	foreach ($parameter in $sourceWrapper.Parameters) {
		$wrapper.Parameters.Add([Mono.Cecil.ParameterDefinition]::new($parameter.Name, $parameter.Attributes,
			$baseline.ImportReference($parameter.ParameterType)))
	}
	$target.Methods.Add($wrapper)

	foreach ($name in @('Install', 'PinBankOwnership', 'SetDelayedSectorOwner')) {
		$from = $source.Methods | Where-Object Name -eq $name
		$to = $target.Methods | Where-Object Name -eq $name
		if (!$from.HasBody -or !$to -or $from.FullName -cne $to.FullName) { throw "Missing compatible RecallContent.$name." }
		$body = [Mono.Cecil.Cil.MethodBody]::new($to)
		$body.InitLocals = $from.Body.InitLocals
		$body.MaxStackSize = $from.Body.MaxStackSize
		foreach ($local in $from.Body.Variables) {
			$body.Variables.Add([Mono.Cecil.Cil.VariableDefinition]::new($baseline.ImportReference($local.VariableType)))
		}
		$instructions = @{}
		foreach ($instruction in $from.Body.Instructions) {
			$copy = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Nop)
			$copy.OpCode = $instruction.OpCode
			$instructions.Add($instruction, $copy)
			$body.Instructions.Add($copy)
		}
		foreach ($instruction in $from.Body.Instructions) {
			$copy = $instructions[$instruction]
			$operand = $instruction.Operand
			if ($null -eq $operand) { continue }
			if ($operand -is [Mono.Cecil.Cil.Instruction]) { $copy.Operand = $instructions[$operand] }
			elseif ($operand -is [Mono.Cecil.Cil.Instruction[]]) {
				$copy.Operand = [Mono.Cecil.Cil.Instruction[]]@($operand | ForEach-Object { $instructions[$_] })
			}
			elseif ($operand -is [Mono.Cecil.Cil.VariableDefinition]) { $copy.Operand = $body.Variables[$operand.Index] }
			elseif ($operand -is [Mono.Cecil.ParameterDefinition]) { $copy.Operand = $to.Parameters[$operand.Index] }
			elseif ($operand -is [Mono.Cecil.MethodDefinition] -and $operand.Module -eq $updated) {
				$copy.Operand = $baseline.GetType($operand.DeclaringType.FullName).Methods | Where-Object FullName -CEQ $operand.FullName
			}
			elseif ($operand -is [Mono.Cecil.FieldDefinition] -and $operand.Module -eq $updated) {
				$copy.Operand = $baseline.GetType($operand.DeclaringType.FullName).Fields | Where-Object FullName -CEQ $operand.FullName
			}
			elseif ($operand -is [Mono.Cecil.TypeDefinition] -and $operand.Module -eq $updated) { $copy.Operand = $baseline.GetType($operand.FullName) }
			elseif ($operand -is [Mono.Cecil.MemberReference]) { $copy.Operand = $baseline.ImportReference($operand) }
			else { $copy.Operand = $operand }
			if ($null -eq $copy.Operand) { throw "Could not copy an operand from RecallContent.$name." }
		}
		foreach ($handler in $from.Body.ExceptionHandlers) {
			$copy = [Mono.Cecil.Cil.ExceptionHandler]::new($handler.HandlerType)
			$copy.TryStart = $instructions[$handler.TryStart]
			if ($handler.TryEnd) { $copy.TryEnd = $instructions[$handler.TryEnd] }
			$copy.HandlerStart = $instructions[$handler.HandlerStart]
			if ($handler.HandlerEnd) { $copy.HandlerEnd = $instructions[$handler.HandlerEnd] }
			if ($handler.FilterStart) { $copy.FilterStart = $instructions[$handler.FilterStart] }
			if ($handler.CatchType) { $copy.CatchType = $baseline.ImportReference($handler.CatchType) }
			$body.ExceptionHandlers.Add($copy)
		}
		$to.Body = $body
	}

	$pin = $target.Methods | Where-Object Name -eq 'PinBankOwnership'
	foreach ($attribute in @($pin.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'IteratorStateMachineAttribute' })) {
		[void]$pin.CustomAttributes.Remove($attribute)
	}
	$version.Constant = '0.4.3'
	$pluginAttribute.ConstructorArguments[2] = [Mono.Cecil.CustomAttributeArgument]::new($baseline.TypeSystem.String, '0.4.3')
	$awake = $plugin.Methods | Where-Object Name -eq 'Awake'
	foreach ($instruction in $awake.Body.Instructions) {
		if ($instruction.Operand -ceq 'Kratyr Companions 0.4.2 loaded.') { $instruction.Operand = 'Kratyr Companions 0.4.3 loaded.' }
	}
	[void](New-Item -ItemType Directory -Path $outputDir -Force)
	$output = Join-Path $outputDir 'KratyrCompanions.dll'
	$baseline.Write($output)
	Write-Host "Built the protocol 14 compatibility update at $output"
}
finally {
	$baseline.Dispose()
	$updated.Dispose()
}
