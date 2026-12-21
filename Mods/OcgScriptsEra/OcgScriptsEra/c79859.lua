local s,id=GetID()
local M=Era.MC
function s.initial_effect(c)
	local e=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,nil,function(_,tp)
		M.search(tp,LOCATION_DECK,M.is,true)
	end)
	c:RegisterEffect(e)
	local gain=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,EVENT_RECOVER,LOCATION_SZONE,nil,function(e,tp)
		if not c:IsRelateToEffect(e) then return end
		local p=1-tp
		local n=M.drug(p)+1
		if Duel.GetFlagEffect(p,id)==0 then Duel.RegisterFlagEffect(p,id,0,0,1,0) end
		Duel.SetFlagEffectLabel(p,id,n)
		if n>=10 then M.create(tp,LOCATION_HAND,1,79885) end
	end)
	gain:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DELAY)
	c:RegisterEffect(gain)
	local gy=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,EVENT_PHASE+PHASE_END,LOCATION_SZONE,nil,function(e,tp)
		if not c:IsRelateToEffect(e) then return end
		local n=Duel.GetMatchingGroupCount(function(tc)
			return tc:IsFaceup() and tc:GetOriginalType()&TYPE_MONSTER~=0 and tc:GetOriginalRace()&RACE_PLANT~=0
		end,tp,0,LOCATION_SZONE,nil)
		M.create(1-tp,LOCATION_GRAVE,n+1,M.standard)
	end)
	gy:SetCountLimit(1)
	c:RegisterEffect(gy)
end
