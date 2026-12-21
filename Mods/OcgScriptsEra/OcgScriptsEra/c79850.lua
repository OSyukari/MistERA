local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,id+EFFECT_COUNT_CODE_OATH,function(_,tp)
		M.search(tp,LOCATION_DECK,M.mon,true)
	end)
	c:RegisterEffect(e)
	M.stat(c,LOCATION_FZONE,true,M.is,function(e)
		return Duel.GetFieldGroupCount(e:GetHandlerPlayer(),0,LOCATION_HAND)*200
	end)
	local win=M.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_FZONE,id+100000,function(e,tp)
		if c:IsRelateToEffect(e) then
			Era.Trigger(c,"overload",nil,5)
			Duel.Win(tp,0x42)
		end
	end)
	win:SetCondition(function(_,tp) return Duel.GetMatchingGroupCount(M.is,tp,0,LOCATION_GRAVE,nil)>=10 end)
	c:RegisterEffect(win)
end
