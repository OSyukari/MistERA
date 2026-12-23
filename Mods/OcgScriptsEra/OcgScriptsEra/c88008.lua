local s,id=GetID()
local X=Era.Eyes
function s.search(tc,tp)
	return tc:IsAbleToHand() and (tc:IsSetCard(SET_RELINQUISHED) or (tc:IsSetCard(SET_MILLENNIUM_OCG)
		and tc:IsType(TYPE_MONSTER) and not Duel.IsExistingMatchingCard(Card.IsCode,tp,LOCATION_ONFIELD+LOCATION_GRAVE,0,1,nil,tc:GetCode())))
end
function s.initial_effect(c)
	c:SetUniqueOnField(1,0,id)
	local activate=X.effect(c,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,nil,function(e,tp)
		if X.active(e) and Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil,tp) and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
			X.search(tp,s.search,LOCATION_DECK,tp)
		end
	end,nil,nil,function(e,tp,eg,ep,ev,re,r,rp,chk)
		local cost=Duel.GetLP(tp)//2
		if chk==0 then return cost>0 and Duel.CheckLPCost(tp,cost) end
		Duel.PayLPCost(tp,cost)
	end)
	activate:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	for _,stat in ipairs({{EFFECT_UPDATE_ATTACK,Card.GetBaseAttack},{EFFECT_UPDATE_DEFENSE,Card.GetBaseDefense}}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetRange(LOCATION_SZONE)
		e:SetCode(stat[1])
		e:SetTargetRange(LOCATION_MZONE,0)
		e:SetTarget(function(_,tc) return tc:IsCode(88005) end)
		e:SetValue(function(_,tc)
			local sum=0
			for eq in aux.Next(X.equips(tc)) do sum=sum+math.max(0,stat[2](eq)) end
			return sum
		end)
		c:RegisterEffect(e)
	end
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,LOCATION_SZONE,EVENT_ATTACK_ANNOUNCE,nil,function(e,tp)
		-- JP 88008 L222-228: pass 1 when Mimic Princess (188005) attacks so 88008_battle branches to SEXTEXT_88008_4_2.
		local a=Duel.GetAttacker()
		if X.active(e) and a then X.scene(c,"battle",nil,a:GetOriginalCode()==188005 and 1 or 0,a) end
	end,nil,function(e,tp)
		local a=Duel.GetAttacker()
		return a and a:IsControler(tp) and a:IsCode(88005) and not Duel.GetAttackTarget() and Era.IsFemaleOpponentDuelist(tp)
	end)
end
