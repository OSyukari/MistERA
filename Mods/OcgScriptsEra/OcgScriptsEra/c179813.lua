local s,id=GetID()

-- 99631 replaces the original card's effects in place until it leaves the field.
function s.initial_effect(c)
	c:EnableCounterPermit(0x1,LOCATION_SZONE)
	local pulse=Era.MC.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EVENT_CHAIN_SOLVED,LOCATION_SZONE,nil,function(_,tp)
		if not c:AddCounter(0x1,2) then return end
		-- Era.Trigger would use the printed card's ID instead of this replacement.
		Era.NotifyCards(tp,nil,{c})
		Stage.Notify("duel:179813:pulse",tp,id,c:GetCounter(0x1),1,Era.OriginOwner(c),Era.OriginCode(c))
	end)
	pulse:SetCondition(function(_,tp,eg,ep,ev,re)
		local tc=re:GetHandler()
		-- Core moves a Spell/Trap to the field before recording its activation location.
		return re:IsHasType(EFFECT_TYPE_ACTIVATE) and tc:IsStatus(STATUS_ACT_FROM_HAND)
			and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and tc:GetOriginalType()&TYPE_PENDULUM==0
			and Era.IsEraCard(tc)
	end)
	c:RegisterEffect(pulse)
end
