--ドラゴンメイドの朝のご挨拶 (Dragonmaid's Morning Greeting)
function c99691.initial_effect(c)
	--Can activate from hand if you control no cards
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e0:SetCondition(c99691.handcon)
	c:RegisterEffect(e0)
	--① Your Standby Phase: SS Lv4- "Dragonmaid" from Deck (negated, Defense), overlay into same-Attribute "Dragonmaid" Xyz in Attack, +600 LP, lock SS to Dragonmaid
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(TIMING_STANDBY_PHASE)
	e1:SetCountLimit(1,99691)
	e1:SetCondition(c99691.condition)
	e1:SetTarget(c99691.target)
	e1:SetOperation(c99691.activate)
	c:RegisterEffect(e1)
	--② GY: When you activate a "Dragonmaid's Night" Spell/Trap, Set this card from GY
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(99691,1))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_CHAIN_SOLVED)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,99691+100000)
	e2:SetCondition(c99691.setcon)
	e2:SetTarget(c99691.settg)
	e2:SetOperation(c99691.setop)
	c:RegisterEffect(e2)
end
function c99691.handcon(e)
	return Duel.GetFieldGroupCount(e:GetHandlerPlayer(),LOCATION_ONFIELD,0)==0
end
function c99691.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp and Duel.GetCurrentPhase()==PHASE_STANDBY
end
function c99691.xyzfilter(c,e,tp,attr)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_XYZ) and c:IsAttribute(attr)
		and c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_XYZ,tp,true,false,POS_FACEUP_ATTACK)
end
function c99691.spfilter(c,e,tp)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsLevelBelow(4)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE)
		and Duel.IsExistingMatchingCard(c99691.xyzfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp,c:GetAttribute())
end
function c99691.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c99691.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,2,tp,LOCATION_DECK+LOCATION_EXTRA)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,600)
end
function c99691.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,c99691.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
		local mc=g:GetFirst()
		if mc and Duel.SpecialSummonStep(mc,0,tp,tp,false,false,POS_FACEUP_DEFENSE) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			mc:RegisterEffect(e1,true)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD)
			mc:RegisterEffect(e2,true)
			Duel.SpecialSummonComplete()
			local attr=mc:GetAttribute()
			if Duel.GetLocationCountFromEx(tp,tp,mc)>0 then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
				local xg=Duel.SelectMatchingCard(tp,c99691.xyzfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp,attr)
				local xyz=xg:GetFirst()
				if xyz then
					xyz:SetMaterial(Group.FromCards(mc))
					Duel.Overlay(xyz,Group.FromCards(mc))
					if Duel.SpecialSummon(xyz,SUMMON_TYPE_XYZ,tp,tp,true,false,POS_FACEUP_ATTACK)>0 then
						xyz:CompleteProcedure()
						Duel.Recover(tp,600,REASON_EFFECT)
						Era.Trigger(c,"greeting",xyz,0,xyz)
					end
				end
			end
		else
			Duel.SpecialSummonComplete()
		end
	end
	--Restrict Special Summons to "Dragonmaid" monsters for the rest of this turn
	local el=Effect.CreateEffect(c)
	el:SetType(EFFECT_TYPE_FIELD)
	el:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	el:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	el:SetTargetRange(1,0)
	el:SetTarget(function(e,sc) return not sc:IsSetCard(SET_DRAGONMAID) end)
	el:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(el,tp)
end
function c99691.setcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==tp and re:IsActiveType(TYPE_SPELL+TYPE_TRAP)
		and re:GetHandler():IsSetCard(SET_DRAGONMAID_NIGHT)
end
function c99691.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsSSetable() and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_LEAVE_GRAVE,c,1,0,0)
end
function c99691.setop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsSSetable() then
		Duel.SSet(tp,c)
	end
end
