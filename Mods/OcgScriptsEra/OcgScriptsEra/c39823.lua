--レイちゃん.zin / SSA-Raye.zin
local s,id=c39823,39823
function s.initial_effect(c)
	--① HOPT Main Phase (from hand): Return 1 ".zin" monster on the field to hand;
	--   SS this card to opp field in Attack Position, then add 1 ".zin" Spell/Trap from Deck to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SPECIAL_SUMMON+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Continuous: Cannot change battle position
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_CANNOT_CHANGE_POSITION)
	c:RegisterEffect(e2)
	--②b Continuous: Cannot be destroyed by battle with an "E.R.A" monster
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	e3:SetValue(s.indval)
	c:RegisterEffect(e3)
end

function s.retfilter(c,tp)
	return c:IsFaceup() and c:IsSetCard(SET_DOT_ZIN) and c:IsAbleToHand()
		and (c:IsControler(1-tp) or Duel.GetLocationCount(1-tp,LOCATION_MZONE,tp)>0)
end
function s.thfilter(c)
	return c:IsSetCard(SET_DOT_ZIN) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp)
			and Duel.IsExistingMatchingCard(s.retfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,tp)
			and Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,PLAYER_ALL,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RTOHAND)
	local g=Duel.SelectMatchingCard(tp,s.retfilter,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,tp)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 and c:IsRelateToEffect(e) then
		if Duel.SpecialSummon(c,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)>0 then
			Era.GrantTouch(c)
			Era.Trigger(c,"zin_expose",c,0,c)
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
			if #sg>0 then
				Duel.SendtoHand(sg,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,sg)
			end
		end
	end
end

function s.indval(e,c)
	return c and Era.IsEraCard(c)
end
