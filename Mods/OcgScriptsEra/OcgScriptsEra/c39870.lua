local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	M.pendulum(c,id,TYPE_MONSTER)
end
