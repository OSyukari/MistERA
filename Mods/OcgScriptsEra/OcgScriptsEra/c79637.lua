--79637 ハニー・トラップ (Honey Trap)
local s,id=GetID()
function s.initial_effect(c)
	--① OPT: If opponent controls a monster whose original owner is you -> choose 1:
	--   ● Draw 3, then discard 2.
	--   ● Special Summon as many monsters as possible from your GY and/or banishment.
	--   ● Opponent discards 1 random card, then chooses and discards 1 more card.
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DRAW+CATEGORY_HANDES+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.ownfilter(c,tp)
	return c:GetOwner()==tp
end
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.ownfilter,tp,0,LOCATION_MZONE,1,nil,tp)
end
function s.spfilter(c,e,tp)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=Duel.IsPlayerCanDraw(tp,3)
	local b2=Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil,e,tp)
	local b3=Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0
	if chk==0 then return b1 or b2 or b3 end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local b1=Duel.IsPlayerCanDraw(tp,3)
	local b2=Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.spfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil,e,tp)
	local b3=Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0
	local ops={}
	local opval={}
	if b1 then ops[#ops+1]=aux.Stringid(id,1) opval[#opval+1]=1 end
	if b2 then ops[#ops+1]=aux.Stringid(id,2) opval[#opval+1]=2 end
	if b3 then ops[#ops+1]=aux.Stringid(id,3) opval[#opval+1]=3 end
	if #ops==0 then return end
	local sel=Duel.SelectOption(tp,table.unpack(ops))
	local op=opval[sel+1]
	if op==1 then
		if Duel.Draw(tp,3,REASON_EFFECT)>0 then
			Duel.BreakEffect()
			Duel.DiscardHand(tp,nil,2,2,REASON_EFFECT+REASON_DISCARD)
		end
	elseif op==2 then
		local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
		if ft<=0 then return end
		if Duel.IsPlayerAffectedByEffect(tp,59822133) then ft=1 end
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.spfilter),tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil,e,tp)
		if #g>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sg=g:Select(tp,1,math.min(ft,#g),nil)
			Duel.SpecialSummon(sg,0,tp,tp,false,false,POS_FACEUP)
		end
	else
		local hg=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
		if #hg>0 then
			local rg=hg:RandomSelect(tp,1)
			Duel.SendtoGrave(rg,REASON_EFFECT+REASON_DISCARD)
		end
		if Duel.GetFieldGroupCount(1-tp,LOCATION_HAND,0)>0 then
			Duel.DiscardHand(1-tp,nil,1,1,REASON_EFFECT+REASON_DISCARD)
		end
	end
	Era.Trigger(e:GetHandler(),"honey_trap",nil,op,e:GetHandler())
end
