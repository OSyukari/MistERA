local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	Era.InitMCSpell(c,id)
end
