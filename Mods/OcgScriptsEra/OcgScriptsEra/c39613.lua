--39613 ツイン・ドスケベ・エッチ・カイザー (Twin Dosukebe Ecchi Kaiser)
local s,id=GetID()
function s.initial_effect(c)
	--① Main Phase (Hand): reveal self -> Gachinko Judge (both reveal top of Deck, shuffle back; S/T = Lv0); if yours >= opp's, Normal Summon without Tribute & draw 1; else send self to GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SUMMON+CATEGORY_DRAW+CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCost(s.gjcost)
	e1:SetTarget(s.gjtg)
	e1:SetOperation(s.gjop)
	c:RegisterEffect(e1)
	--② Start of your Battle Phase: other monsters you control cannot attack this turn; gain half their combined ATK until End Phase
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_ATKCHANGE)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.bpcon)
	e2:SetOperation(s.bpop)
	c:RegisterEffect(e2)
	--③ Mandatory when destroying a monster by battle: permanently gain half its original ATK; first time per turn, can make a second attack in a row
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_ATKCHANGE)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_BATTLE_DESTROYING)
	e3:SetCondition(aux.bdocon)
	e3:SetOperation(s.bdop)
	c:RegisterEffect(e3)
end

function s.gjcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return not e:GetHandler():IsPublic() end
	Duel.ConfirmCards(1-tp,e:GetHandler())
end
function s.gjtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.GetFieldGroupCount(tp,LOCATION_DECK,0)>0
		and Duel.IsPlayerCanDraw(tp,1) end
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.cardlv(tc)
	if not tc or not tc:IsType(TYPE_MONSTER) then return 0 end
	if tc:IsType(TYPE_XYZ) then return tc:GetOriginalRank() end
	if tc:IsType(TYPE_LINK) then return tc:GetOriginalLink() end
	return tc:GetOriginalLevel()
end
function s.gjop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc1=Duel.GetDecktopGroup(tp,1):GetFirst()
	local tc2=Duel.GetDecktopGroup(1-tp,1):GetFirst()
	if tc1 then Duel.ConfirmDecktop(tp,1) end
	if tc2 then Duel.ConfirmDecktop(1-tp,1) end
	local lv1=s.cardlv(tc1)
	local lv2=s.cardlv(tc2)
	if tc1 then Duel.ShuffleDeck(tp) end
	if tc2 then Duel.ShuffleDeck(1-tp) end
	Era.Trigger(c,"reveal",nil,lv1,c)
	if not c:IsRelateToEffect(e) then return end
	if lv1>=lv2 and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		--Normal Summon without Tribute (ignores normal summon limit for this effect)
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DECREASE_TRIBUTE)
		e1:SetValue(0x20002)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(e1)
		if c:IsSummonable(true,nil) then
			Duel.Summon(tp,c,true,nil)
		else
			Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP_ATTACK)
		end
		Duel.Draw(tp,1,REASON_EFFECT)
	else
		Duel.SendtoGrave(c,REASON_EFFECT)
	end
end

function s.bpcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function s.bpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not (c:IsRelateToEffect(e) and c:IsFaceup()) then return end
	local g=Duel.GetMatchingGroup(Card.IsFaceup,tp,LOCATION_MZONE,0,c)
	local sum=0
	for tc in aux.Next(g) do
		sum=sum+math.max(0,tc:GetAttack())
	end
	local elock=Effect.CreateEffect(c)
	elock:SetType(EFFECT_TYPE_FIELD)
	elock:SetCode(EFFECT_CANNOT_ATTACK)
	elock:SetTargetRange(LOCATION_MZONE,0)
	elock:SetTarget(function(eff,tc) return tc~=eff:GetHandler() end)
	elock:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(elock,tp)
	local boost=math.floor(sum/2)
	if boost>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(boost)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(e1)
	end
	-- Generic rewrite (JP 39613 L152-197): fan out per affected face-up monster so each eligible recipient runs independently.
	for tc in aux.Next(g) do
		Era.Trigger(c,"battle_boost",tc,boost,c)
	end
end

function s.bdop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if not (c:IsRelateToEffect(e) and c:IsFaceup()) then return end
	local atk=bc and math.floor(math.max(0,bc:GetBaseAttack())/2) or 0
	if atk>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(atk)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e1)
	end
	if Duel.GetFlagEffect(tp,id+200000)==0 then
		Duel.RegisterFlagEffect(tp,id+200000,RESET_PHASE+PHASE_END,0,1)
		if c:IsChainAttackable() then
			Duel.ChainAttack()
		end
	end
	if bc then Era.Trigger(c,"destroy_boost",bc,atk,c) end
end
