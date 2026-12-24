--99671 ハゥニィトリック・ルァーダンス (Hornytrick Lure Dance)
local s,id=GetID()
local SET_HORNYTRICK=SET_HORNYTRICK or 0xe7f
function s.initial_effect(c)
	--① Opponent Special Summons 1 monster from hand/Deck, then flips 1 face-up monster they control face-down Defense Position
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② GY during your End Phase: opponent may banish 1 card from hand/ED face-down, else skip opponent's next Draw Phase
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_REMOVE)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1)
	e2:SetCondition(s.dpcon)
	e2:SetOperation(s.dpop)
	c:RegisterEffect(e2)
end
function s.spfilter(c,e,opp)
	return c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,opp,false,false)
end
function s.posfilter(c)
	return c:IsFaceup() and c:IsCanTurnSet()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,1-tp,LOCATION_HAND+LOCATION_DECK,0,1,nil,e,1-tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,LOCATION_HAND+LOCATION_DECK)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local opp=1-tp
	if Duel.GetLocationCount(opp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(opp,s.spfilter,opp,LOCATION_HAND+LOCATION_DECK,0,1,1,nil,e,opp)
	if #g>0 and Duel.SpecialSummon(g,0,opp,opp,false,false,POS_FACEUP)>0 then
		local pg=Duel.GetMatchingGroup(s.posfilter,opp,LOCATION_MZONE,0,nil)
		if #pg>0 then
			Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_POSCHANGE)
			local sg=pg:Select(opp,1,1,nil)
			Duel.ChangePosition(sg,POS_FACEDOWN_DEFENSE)
		end
	end
end
function s.htfilter(c)
	return c:IsSetCard(SET_HORNYTRICK) and c:IsType(TYPE_MONSTER)
end
function s.rmfilter(c)
	return c:IsAbleToRemove(c:GetControler(),POS_FACEDOWN)
end
function s.dpcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
		and Duel.IsExistingMatchingCard(s.htfilter,tp,LOCATION_MZONE,0,1,nil)
		and not Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil)
		and Duel.IsExistingMatchingCard(s.rmfilter,1-tp,LOCATION_HAND+LOCATION_EXTRA,0,1,nil)
end
function s.dpop(e,tp,eg,ep,ev,re,r,rp)
	local opp=1-tp
	local g=Duel.GetMatchingGroup(s.rmfilter,opp,LOCATION_HAND+LOCATION_EXTRA,0,nil)
	if #g>0 and Duel.SelectYesNo(opp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_REMOVE)
		local sg=g:Select(opp,1,1,nil)
		if Duel.Remove(sg,POS_FACEDOWN,REASON_EFFECT)>0 then return end
	end
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_SKIP_DP)
	e1:SetTargetRange(0,1)
	e1:SetReset(RESET_PHASE+PHASE_DRAW+RESET_OPPO_TURN)
	Duel.RegisterEffect(e1,tp)
end
