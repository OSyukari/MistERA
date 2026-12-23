local s,id=GetID()
local M=Era.MC

local function stage(tp)
	return Duel.GetFlagEffectLabel(tp,99631) or 0
end

function s.initial_effect(c)
	local forced=EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F
	local finish=M.effect(c,forced,EVENT_PHASE+PHASE_END,LOCATION_GRAVE,nil,function(e,tp)
		if not c:IsRelateToEffect(e) then return end
		Era.Trigger(c,"endPhase",nil,stage(tp))
		Duel.Recover(1-tp,500,REASON_EFFECT)
		Duel.Recover(tp,500,REASON_EFFECT)
	end)
	finish:SetCountLimit(1)
	finish:SetCondition(function(_,tp) return Duel.GetTurnPlayer()==tp and stage(tp)>=1 end)
	c:RegisterEffect(finish)

	local battle=M.effect(c,forced,EVENT_PHASE+PHASE_BATTLE_START,LOCATION_GRAVE,nil,function(e,tp)
		if c:IsRelateToEffect(e) then Era.Trigger(c,"battle",nil,stage(tp)) end
	end)
	battle:SetCountLimit(1)
	battle:SetCondition(function(_,tp) return stage(tp)>=2 end)
	c:RegisterEffect(battle)

	local direct=M.effect(c,forced,EVENT_ATTACK_ANNOUNCE,LOCATION_GRAVE,nil,s.direct)
	direct:SetCondition(function(_,tp) return stage(tp)>=3 and Duel.GetAttackTarget()==nil end)
	c:RegisterEffect(direct)
end

function s.direct(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.NegateAttack()
	-- Keep the executable LIFE_CHANGE order, independent of who declared the attack.
	-- Option A (99631 ERB L515-527, L731-753): pass attacker side on direct (bit 0 = opponent 1-tp attacking)
	-- and post-damage outcome flags on directRide/directSolo (bit 0 = tp LP<=0, bit 1 = other<1500, bit 2 = 1-tp LP<=0).
	local other=EraDuelistShapeDamage and EraDuelistShapeDamage[1-tp] or 0
	local own=math.max(500,(EraDuelistTechnique and EraDuelistTechnique[tp] or 0)*500)
	local atkFrame=Duel.GetTurnPlayer()==1-tp and 1 or 0
	Era.Trigger(c,"direct",nil,other,nil,tp,atkFrame)
	Duel.Damage(1-tp,other,REASON_EFFECT)
	Duel.Damage(tp,own,REASON_EFFECT)
	local endFrame=(Duel.GetLP(tp)<=0 and 1 or 0)+(other<1500 and 2 or 0)+(Duel.GetLP(1-tp)<=0 and 4 or 0)
	Era.Trigger(c,Duel.GetRandomNumber(0,1)==0 and "directRide" or "directSolo",nil,500,nil,tp,endFrame)
end
