--ドラグマーラのドゥルガー・フルルドリス (Dogmarra Durga Fleurdelis)
function c39775.initial_effect(c)
	--① Either Main Phase (Quick Effect, HOPT): if a gendered monster is on the field, SS from hand + apply opp gender branches
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_DISABLE+CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,39775)
	e1:SetCondition(c39775.spcon)
	e1:SetTarget(c39775.sptg)
	e1:SetOperation(c39775.spop)
	c:RegisterEffect(e1)
	--② Your female monsters inflict piercing battle damage
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_PIERCE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(function(e,tc) return Era.FemaleFilter(tc) end)
	c:RegisterEffect(e2)
	--② Your "Dogmarra" monsters deal double battle damage when battling a monster
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_CHANGE_BATTLE_DAMAGE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetTargetRange(LOCATION_MZONE,0)
	e3:SetTarget(c39775.damtg)
	e3:SetValue(aux.ChangeBattleDamage(1,DOUBLE_DAMAGE))
	c:RegisterEffect(e3)
end
function c39775.genderedfilter(c)
	return c:IsFaceup() and Era.Gender(c)~=ERA_GENDER_NONE
end
function c39775.spcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return (ph==PHASE_MAIN1 or ph==PHASE_MAIN2)
		and Duel.IsExistingMatchingCard(c39775.genderedfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil)
end
function c39775.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function c39775.nonfemfilter(c)
	return c:IsFaceup() and not Era.IsFemale(c)
end
function c39775.maidenfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and c:IsLevel(4) and Era.IsVirtuousMaiden(c)
		and (c:IsAbleToHand() or (Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)))
end
function c39775.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)==0 then return end
	local hasNonFem=Duel.IsExistingMatchingCard(c39775.nonfemfilter,tp,0,LOCATION_MZONE,1,nil)
	local hasFem=Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,0,LOCATION_MZONE,1,nil)
	--● Male or Genderless on opponent's field: negate 1 opponent monster's effects
	if hasNonFem and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISABLE)
		local g=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
		local tc=g:GetFirst()
		if tc then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
			tc:RegisterEffect(e1)
			local e2=Effect.CreateEffect(c)
			e2:SetType(EFFECT_TYPE_SINGLE)
			e2:SetCode(EFFECT_DISABLE_EFFECT)
			e2:SetValue(RESET_TURN_SET)
			e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
			tc:RegisterEffect(e2)
		end
	end
	--● Female on opponent's field: add or SS 1 Level 4 "Virtuous Maiden" monster from your GY
	if hasFem and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(c39775.maidenfilter),tp,LOCATION_GRAVE,0,1,nil,e,tp) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39775.maidenfilter),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
		local tc=g:GetFirst()
		if tc then
			local canSp=Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and tc:IsCanBeSpecialSummoned(e,0,tp,false,false)
			local canTh=tc:IsAbleToHand()
			if canSp and (not canTh or Duel.SelectOption(tp,1190,1152)==1) then
				Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)
			else
				Duel.SendtoHand(tc,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,tc)
			end
		end
	end
	-- JP 39775 L185-197: fires unconditionally after Special Summon regardless of opponent gender branches
	Era.Trigger(c,"knight",c,0,c)
end
function c39775.damtg(e,c)
	return c:IsSetCard(SET_DOGMARRA) and c:GetBattleTarget()~=nil
end
